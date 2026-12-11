using Dumbo.Domain.Entities;
using Dumbo.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Dumbo.Api.Tests;

/// <summary>
/// Integration tests against a real PostgreSQL instance verifying that the description and unit of
/// measure migration preserves existing catalog rows (defaulting <c>UnitOfMeasure</c> to
/// <c>"Unidad"</c> and <c>Description</c> to <c>null</c>) and keeps legacy inserts working.
/// </summary>
[Collection("PostgreSQL migrations")]
public sealed class ProductDescriptionAndUnitMigrationTests
{
    // Last migration prior to description and unit columns: the table does not yet have them
    private const string PreviousMigration = "20261207054416_CompletarFlujoWebpay";
    
    [PostgresFact]
    public async Task Existing_products_are_kept_with_unit_Unidad_and_no_description()
    {
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Dumbo"] = Environment.GetEnvironmentVariable("DUMBO_TEST_DATABASE"),
                    ["Email:WorkerEnabled"] = "false"
                }));
        });
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DumboDbContext>();
        var migrator = db.GetService<IMigrator>();
        var sku = $"UNI-{Guid.NewGuid():N}";

        // 1. Roll back to the prior schema and insert a product matching catalogo-demo.sql
        await migrator.MigrateAsync(PreviousMigration);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO products (sku, name, category, presentation, price, stock)
            VALUES ({sku}, 'Producto previo', 'Despensa', '1 kg', 1990, 7)
            """);

        // 2. Apply the new migration.
        await migrator.MigrateAsync();

        // 3. Existing row stays intact and receives the default column values
        var product = await db.Set<Product>().AsNoTracking().SingleAsync(p => p.Sku == sku);
        Assert.Equal("Producto previo", product.Name);
        Assert.Equal(1990m, product.Price);
        Assert.Equal(7, product.Stock);
        Assert.Equal("Unidad", product.UnitOfMeasure);
        Assert.Null(product.Description);

        // 4. An INSERT omitting the new columns (as in the seed script) continues to succeed
        var demoSku = $"UNI-{Guid.NewGuid():N}";
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO products (sku, name, category, presentation, price, stock)
            VALUES ({demoSku}, 'Sin unidad explícita', 'Despensa', '1 kg', 1500, 3)
            """);
        Assert.Equal("Unidad", await db.Set<Product>().Where(p => p.Sku == demoSku)
            .Select(p => p.UnitOfMeasure).SingleAsync());
    }
}
