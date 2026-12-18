using System.Net.Http.Json;
using System.Text.Json;
using Dumbo.Domain.Entities;
using Dumbo.Domain.Enums;
using Dumbo.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Scenario = Dumbo.Api.Tests.CartEndpointTests.Scenario;

namespace Dumbo.Api.Tests;

[Collection("PostgreSQL migrations")]
public sealed class ReportPublisherTests
{
    [PostgresFact]
    public async Task Cuts_are_published_complete_and_read_by_the_api()
    {
        var cs = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DUMBO_TEST_DATABASE")) { Pooling = false };
        await using var host = new NpgsqlConnection(cs.ConnectionString);
        await host.OpenAsync();
        cs.Database = $"dumbo_reports_{Guid.NewGuid():N}";
        await new NpgsqlCommand($"CREATE DATABASE {cs.Database}", host).ExecuteNonQueryAsync();
        try
        {
            await using var reports = new NpgsqlConnection(cs.ConnectionString);
            await reports.OpenAsync();
            await ExecuteAsync(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "reportes.sql")));

            await using var env = await Scenario.StartAsync(b => b.UseSetting("ConnectionStrings:Reports", cs.ConnectionString));
            await using var scope = env.Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<DumboDbContext>();
            var admin = Scenario.NewAccount(UserRole.Admin);
            var paidAt = DateTime.UtcNow.AddMinutes(-1);
            var sold = Order(4980);
            var mismatched = Order(1);
            db.AddRange(admin, sold, mismatched);
            await db.SaveChangesAsync();
            var publisher = new ReportPublisher(new ReportSource(db), scope.ServiceProvider.GetRequiredService<IConfiguration>(),
                TimeProvider.System, NullLogger<ReportPublisher>.Instance);

            Assert.True(await publisher.PublishAsync(manual: false, CancellationToken.None));
            Assert.False(await publisher.PublishAsync(manual: false, CancellationToken.None));
            Assert.True(await publisher.PublishAsync(manual: true, CancellationToken.None));

            Assert.Equal(2L, await ScalarAsync("SELECT count(*) FROM reportes.cortes"));
            Assert.Equal(1L, await ScalarAsync("SELECT count(DISTINCT corte_id) FROM reportes.ventas_linea"));
            Assert.Equal(4980m, await ScalarAsync($"SELECT importe FROM reportes.ventas_linea WHERE pedido_id = '{sold.Id}'"));
            Assert.Equal("TOTAL_DESCUADRADO",
                await ScalarAsync($"SELECT motivos[1] FROM reportes.exclusiones WHERE pedido_id = '{mismatched.Id}'"));

            using var client = env.CreateClient(admin);
            var summary = await client.GetFromJsonAsync<JsonElement>("/api/admin/reports/summary");
            Assert.Equal(0, summary.GetProperty("filasInvalidasDelCorte").GetInt32());
            Assert.Equal(await ScalarAsync("SELECT importe_reportado FROM reportes.cortes ORDER BY id DESC LIMIT 1"),
                summary.GetProperty("datos").GetProperty("ventas").GetDecimal());
            var excluded = summary.GetProperty("exclusiones");
            Assert.Equal(await ScalarAsync("SELECT pedidos_excluidos FROM reportes.cortes ORDER BY id DESC LIMIT 1"),
                excluded.GetProperty("pedidos").GetInt32());
            Assert.Equal(await ScalarAsync("SELECT importe_excluido FROM reportes.cortes ORDER BY id DESC LIMIT 1"),
                excluded.GetProperty("importe").GetDecimal());
            var stock = await client.GetFromJsonAsync<JsonElement>("/api/admin/reports/stock-by-category");
            Assert.False(stock.GetProperty("sinDatos").GetBoolean());

            // A failed cut leaves the previous one untouched.
            var missing = await db.Set<Product>().MaxAsync(product => product.Id) + 1;
            var duplicate = new Product { Id = missing + 1, Sku = $"DUP-{missing}", Name = "Pan", Category = env.Product.Category,
                Presentation = "1 un", Price = 1 };
            db.Add(duplicate);
            await db.SaveChangesAsync();
            await ExecuteAsync($"INSERT INTO reportes.equivalencias VALUES ({duplicate.Id}, {missing})");
            await Assert.ThrowsAsync<InvalidOperationException>(() => publisher.PublishAsync(manual: true, CancellationToken.None));
            Assert.Equal(2L, await ScalarAsync("SELECT count(*) FROM reportes.cortes"));
            db.Remove(duplicate);
            await db.SaveChangesAsync();

            PurchaseOrder Order(decimal total) => new()
            {
                ClientId = env.Customer.Id,
                CreatedAt = paidAt.AddMinutes(-1),
                ReservedUntil = paidAt.AddMinutes(15),
                Total = total,
                PaymentState = PurchasePaymentState.Paid,
                PaidAt = paidAt,
                Lines = [new() { ProductId = env.Product.Id, Sku = env.Product.Sku, Name = "Pan", UnitPrice = 2490, Quantity = 2 }]
            };

            async Task ExecuteAsync(string sql) => await new NpgsqlCommand(sql, reports).ExecuteNonQueryAsync();
            async Task<object?> ScalarAsync(string sql) => await new NpgsqlCommand(sql, reports).ExecuteScalarAsync();
        }
        finally
        {
            await new NpgsqlCommand($"DROP DATABASE {cs.Database} WITH (FORCE)", host).ExecuteNonQueryAsync();
        }
    }
}
