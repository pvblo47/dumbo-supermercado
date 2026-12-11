using Dumbo.Domain.Entities;
using Dumbo.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Dumbo.Api.Tests;

/// <summary>
/// Integration tests against a real PostgreSQL instance verifying that the
/// <c>AgregarStockMinimo</c> migration preserves existing catalog rows (defaulting to
/// <c>stock_min = 0</c>) and that the database rejects negative values.
/// </summary>
[Collection("PostgreSQL migrations")]
public sealed class ProductStockMinimumTests
{
    // Migration immediately prior to stock_min: the catalog table does not yet have the column.
    private const string PreviousMigration = "20261128204649_CrearCarrito";

    private static WebApplicationFactory<Program> CreateFactory(string? connectionString = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Dumbo"] = connectionString ?? Environment.GetEnvironmentVariable("DUMBO_TEST_DATABASE"),
                    ["Email:WorkerEnabled"] = "false"
                }));
        });

    [PostgresFact]
    public async Task Existing_products_are_kept_and_get_a_minimum_of_zero()
    {
        var schema = $"stock_min_{Guid.NewGuid():N}";
        var connectionString = Environment.GetEnvironmentVariable("DUMBO_TEST_DATABASE")!;
        var isolated = new NpgsqlConnectionStringBuilder(connectionString) { SearchPath = schema };
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var create = new NpgsqlCommand($"CREATE SCHEMA {schema}", connection);
        await create.ExecuteNonQueryAsync();

        try
        {
            await VerifyUpgradeAsync(isolated.ConnectionString);
        }
        finally
        {
            await using var drop = new NpgsqlCommand($"DROP SCHEMA {schema} CASCADE", connection);
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static async Task VerifyUpgradeAsync(string isolatedConnectionString)
    {
        await using var factory = CreateFactory(isolatedConnectionString);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DumboDbContext>();
        var migrator = db.GetService<IMigrator>();
        var sku = $"MIN-{Guid.NewGuid():N}";

        // 1. Prepare the schema used before the stock_min migration.
        await migrator.MigrateAsync(PreviousMigration);

        // 2. Insert a pre-existing product using the earlier schema (matching catalogo-demo.sql).
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO products (sku, name, category, presentation, price, stock)
            VALUES ({sku}, 'Producto previo', 'Despensa', '1 kg', 1990, 7)
            """);

        // 3. Apply the new migration.
        await migrator.MigrateAsync();

        // 4. Verify the product remains intact with stock_min defaulting to 0.
        var product = await db.Set<Product>().AsNoTracking().SingleAsync(p => p.Sku == sku);
        Assert.Equal("Producto previo", product.Name);
        Assert.Equal(1990m, product.Price);
        Assert.Equal(7, product.Stock);
        Assert.Equal(0, product.StockMin);

        // 5. Inserting without stock_min (as in the seed script) still works and uses DEFAULT 0.
        var demoSku = $"MIN-{Guid.NewGuid():N}";
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO products (sku, name, category, presentation, price, stock)
            VALUES ({demoSku}, 'Sin mínimo explícito', 'Despensa', '1 kg', 1500, 3)
            """);
        Assert.Equal(0, await db.Set<Product>().Where(p => p.Sku == demoSku).Select(p => p.StockMin).SingleAsync());
    }

    [PostgresFact]
    public async Task The_minimum_is_stored_and_negative_values_are_rejected_by_the_database()
    {
        await using var factory = CreateFactory();
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DumboDbContext>();
        await db.Database.MigrateAsync();

        var product = new Product
        {
            Sku = $"MIN-{Guid.NewGuid():N}", Name = "Con mínimo", Category = "Lácteos",
            Presentation = "1 litro", Price = 1190m, Stock = 10, StockMin = 5
        };
        db.Add(product);
        await db.SaveChangesAsync();
        Assert.Equal(5, await db.Set<Product>().Where(p => p.Id == product.Id)
            .Select(p => p.StockMin).SingleAsync());

        // A negative minimum violates ck_products_stock_min: enforced at the DB level, not only in the API.
        var ex = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlAsync($"""
            INSERT INTO products (sku, name, category, presentation, price, stock, stock_min)
            VALUES ({$"MIN-{Guid.NewGuid():N}"}, 'Negativo', 'Despensa', '1 kg', 1000, 1, -1)
            """));
        Assert.Equal("ck_products_stock_min", ex.ConstraintName);
    }
}
