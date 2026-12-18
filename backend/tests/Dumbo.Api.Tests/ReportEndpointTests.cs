using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dumbo.Domain.Enums;
using Dumbo.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Scenario = Dumbo.Api.Tests.CartEndpointTests.Scenario;

namespace Dumbo.Api.Tests;

[Collection("PostgreSQL migrations")]
public sealed class ReportEndpointTests
{
    private const string Root = "/api/admin/reports/";

    [PostgresFact]
    public async Task Reports_read_only_the_published_snapshot_and_require_admin()
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DUMBO_TEST_DATABASE"))
            { Pooling = false };
        await using var host = new NpgsqlConnection(cs.ConnectionString);
        await host.OpenAsync();
        cs.Database = $"dumbo_reports_{Guid.NewGuid():N}";
        await new NpgsqlCommand($"CREATE DATABASE {cs.Database}", host).ExecuteNonQueryAsync();
        try
        {
            await using var db = new NpgsqlConnection(cs.ConnectionString);
            await db.OpenAsync();
            await new NpgsqlCommand("""
                CREATE SCHEMA reportes;
                CREATE TABLE reportes.cortes(id int, published_at timestamptz, pedidos_sin_fecha int, importe_sin_fecha numeric);
                CREATE TABLE reportes.exclusiones(corte_id int, dia date, importe numeric, motivos text[]);
                CREATE TABLE reportes.ventas_linea(corte_id int, pedido_id uuid, dia date, producto_id int,
                  nombre text, categoria text, unidades int, importe numeric);
                CREATE TABLE reportes.stock_categoria(corte_id int, categoria text, unidad text, stock int);
                """, db).ExecuteNonQueryAsync();
            await using var env = await Scenario.StartAsync(b => b.UseSetting("ConnectionStrings:Reports", cs.ConnectionString));
            using var scope = env.Factory.Services.CreateScope();
            var app = scope.ServiceProvider.GetRequiredService<DumboDbContext>();
            var admin = Scenario.NewAccount(UserRole.Admin);
            app.Add(admin);
            await app.SaveChangesAsync();
            using var client = env.CreateClient(admin);
            using var anonymous = env.Factory.CreateClient();
            using var worker = env.CreateClient(env.Worker);
            using var customer = env.CreateClient(env.Customer);
            async Task<JsonElement> Get(string path) => await client.GetFromJsonAsync<JsonElement>(Root + path);
            foreach (var route in new[] { "summary", "products", "categories", "stock-by-category" })
            {
                Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Root + route)).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await worker.GetAsync(Root + route)).StatusCode);
                Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync(Root + route)).StatusCode);
                var empty = await Get(route);
                Assert.True(empty.GetProperty("sinDatos").GetBoolean());
                Assert.Equal(JsonValueKind.Null, empty.GetProperty("corte").ValueKind);
                Assert.Equal("Sin datos para el período seleccionado", empty.GetProperty("mensaje").GetString());
            }
            Assert.Equal(0, (await Get("summary")).GetProperty("exclusiones").GetProperty("pedidosSinFecha").GetInt32());
            await new NpgsqlCommand("""
                INSERT INTO reportes.cortes VALUES (1,'2026-12-01',9,9000),(2,'2026-12-12',1,700),(3,NULL,9,9000);
                INSERT INTO reportes.exclusiones VALUES
                  (1,'2026-12-01',9000,'{PRECIO_CERO}'),
                  (2,'2026-12-01',400,'{PRECIO_CERO,TOTAL_DESCUADRADO}'),
                  (2,'2026-12-02',500,'{TOTAL_DESCUADRADO}'),
                  (2,'2026-12-20',600,'{TOTAL_DESCUADRADO}');
                INSERT INTO reportes.ventas_linea VALUES
                  (1,md5('1')::uuid,'2026-12-01',1,'Pan','A',50,50000),
                  (3,md5('1')::uuid,'2026-12-01',1,NULL,'A',50,50000),
                  (2,md5('1')::uuid,'2026-12-01',1,'Pan','A',2,2000),
                  (2,md5('1')::uuid,'2026-12-01',2,'Leche','B',1,3000),
                  (2,md5('2')::uuid,'2026-12-02',1,'PAN','A',2,5000),
                  (2,md5('3')::uuid,'2026-12-01',3,NULL,'B',1,2500),
                  (2,md5('3')::uuid,'2026-12-01',1,'Pan','A',20,20000),
                  (2,md5('4')::uuid,'2026-12-02',4,'Error','B',-1,1000),
                  (2,md5('5')::uuid,'2026-12-01',1,'Pan','A',12,12000),
                  (2,md5('5')::uuid,'2026-12-04',5,'Otro','C',1,1000);
                INSERT INTO reportes.stock_categoria VALUES
                  (1,'A','kg',99),(2,'A','kg',0),(2,'A','unidad',10),(2,'B','kg',3),(2,'A','kg',-2);
                """, db).ExecuteNonQueryAsync();
            var report = await Get("summary");
            Assert.Equal(5, report.GetProperty("filasInvalidasDelCorte").GetInt32());
            var totals = report.GetProperty("datos");
            Assert.Equal(10000, totals.GetProperty("ventas").GetDecimal());
            Assert.Equal(2, totals.GetProperty("pedidos").GetInt32());
            Assert.Equal(5000, totals.GetProperty("ticketPromedio").GetDecimal());
            Assert.Equal(2.5m, totals.GetProperty("unidadesPromedio").GetDecimal());
            Assert.Equal(2, totals.GetProperty("pedidosPorDia").GetArrayLength());
            var filtered = await Get("summary?from=2026-12-01&to=2026-12-01&category=A");
            Assert.Equal(2000, filtered.GetProperty("datos").GetProperty("ventas").GetDecimal());
            Assert.Equal(1, filtered.GetProperty("datos").GetProperty("pedidos").GetInt32());
            var excluded = report.GetProperty("exclusiones");
            Assert.Equal((3, 1500m), (excluded.GetProperty("pedidos").GetInt32(), excluded.GetProperty("importe").GetDecimal()));
            Assert.Equal((1, 700m),
                (excluded.GetProperty("pedidosSinFecha").GetInt32(), excluded.GetProperty("importeSinFecha").GetDecimal()));
            Assert.Equal(["TOTAL_DESCUADRADO:2", "PRECIO_CERO:1"], excluded.GetProperty("motivos").EnumerateArray()
                .Select(reason => $"{reason.GetProperty("motivo")}:{reason.GetProperty("pedidos")}"));
            Assert.Equal(400, filtered.GetProperty("exclusiones").GetProperty("importe").GetDecimal());
            // A period can have exclusions even when none of its sales are valid.
            var onlyExcluded = await Get("summary?from=2026-12-20&to=2026-12-20");
            Assert.True(onlyExcluded.GetProperty("sinDatos").GetBoolean());
            Assert.Equal(1, onlyExcluded.GetProperty("exclusiones").GetProperty("pedidos").GetInt32());
            Assert.True((await Get("categories?category=C")).GetProperty("sinDatos").GetBoolean());
            Assert.Equal(4, (await Get("categories")).GetProperty("datos")[0].GetProperty("unidades").GetInt32());
            Assert.True((await Get("summary?category=X")).GetProperty("sinDatos").GetBoolean());
            var products = (await Get("products")).GetProperty("datos");
            Assert.Equal(2, products.GetArrayLength());
            Assert.Equal(4, products[0].GetProperty("unidades").GetInt32());
            var stock = (await Get("stock-by-category?category=A")).GetProperty("datos");
            Assert.Equal(2, stock.GetArrayLength());
            Assert.Equal(0, stock[0].GetProperty("stock").GetInt32());
            await new NpgsqlCommand("""
                INSERT INTO reportes.ventas_linea SELECT 2,gen_random_uuid(),'2026-12-03',n,'Otro',n::text,n,1000
                FROM generate_series(10,15) n;
                """, db).ExecuteNonQueryAsync();
            var top = (await Get("categories")).GetProperty("datos");
            Assert.Equal(5, top.GetArrayLength());
            Assert.Equal("15", top[0].GetProperty("categoria").GetString());
            foreach (var invalid in new[] { "stock-by-category?from=2026-12-01", "summary?from=2026-12-02&to=2026-12-01" })
                Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(Root + invalid)).StatusCode);
            await new NpgsqlCommand("DROP TABLE reportes.ventas_linea", db).ExecuteNonQueryAsync();
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync(Root + "summary")).StatusCode);
        }
        finally
        {
            await new NpgsqlCommand($"DROP DATABASE {cs.Database}", host).ExecuteNonQueryAsync();
        }
    }
}
