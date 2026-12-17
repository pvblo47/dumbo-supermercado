using Dumbo.Domain.Entities;
using Dumbo.Domain.Enums;
using Dumbo.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using static Dumbo.Domain.Enums.PurchasePaymentState;

var chile = TimeZoneInfo.FindSystemTimeZoneById("America/Santiago");
var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, chile));
var cutoff = args.Length == 0 ? today : DateOnly.ParseExact(args.Single(), "yyyy-MM-dd");
var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("DUMBO_DEMO_DB") ?? "");
if (connection.Host != "127.0.0.1" || connection.Database != "dumbo_demo_h3" || cutoff > today)
{
    Console.Error.WriteLine("Se requiere dumbo_demo_h3 en 127.0.0.1 y una fecha de corte válida hasta hoy.");
    return 1;
}

await using var db = new DumboDbContext(new DbContextOptionsBuilder<DumboDbContext>()
    .UseNpgsql(connection.ConnectionString).Options);
await db.Database.OpenConnectionAsync();
if (!await db.Database.SqlQueryRaw<bool>("SELECT current_database() = 'dumbo_demo_h3' AND NOT pg_is_in_recovery() AS \"Value\"").SingleAsync())
    return 1;
if (await db.Database.SqlQueryRaw<bool>("SELECT EXISTS (SELECT FROM pg_tables WHERE schemaname = 'public' AND tablename <> '__EFMigrationsHistory') AS \"Value\"").SingleAsync()
    && (await db.Database.GetPendingMigrationsAsync()).Any())
{
    Console.Error.WriteLine("Usa una base vacía o con todas las migraciones aplicadas.");
    return 1;
}
await db.Database.MigrateAsync();
await using var transaction = await db.Database.BeginTransactionAsync();
await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(730008)");
var products = db.Set<Product>();
if (await db.Users.AnyAsync() || await products.AnyAsync() || await db.PurchaseOrders.AnyAsync())
{
    Console.Error.WriteLine("Base ocupada. No se insertaron ni reemplazaron datos.");
    return 2;
}

var password = Environment.GetEnvironmentVariable("DUMBO_DEMO_PASSWORD");
if (string.IsNullOrWhiteSpace(password) || password.Length < 12)
{
    Console.Error.WriteLine("Define DUMBO_DEMO_PASSWORD con al menos 12 caracteres.");
    return 1;
}
await db.Database.ExecuteSqlRawAsync(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "catalogo-demo.sql")));
await products.Where(p => p.Sku.StartsWith("DEMO-")).ExecuteUpdateAsync(u => u.SetProperty(p => p.StockMin, 5));
var catalog = await products.ToDictionaryAsync(p => p.Sku);
DateTime At(int daysAgo) => TimeZoneInfo.ConvertTimeToUtc(cutoff.AddDays(-daysAgo).ToDateTime(new TimeOnly(12, 0)), chile);
User Account(string name, UserRole role)
{
    var user = new User
    {
        FirstName = name, LastName = "Demo", Email = name.ToLowerInvariant() + "@example.invalid",
        Phone = $"+5690000000{db.Users.Local.Count + 1}", CreatedAt = At(15),
        Role = role, Status = UserStatus.Active, SessionVersion = Guid.NewGuid()
    };
    user.PasswordHash = new PasswordHasher<User>().HashPassword(user, password);
    db.Users.Add(user);
    return user;
}
var ana = Account("Ana", UserRole.Client);
var bruno = Account("Bruno", UserRole.Client);
Account("Carla", UserRole.Worker);
Account("Dario", UserRole.Admin);

void Order(User client, int days, PurchasePaymentState state, params (string sku, int quantity)[] items)
{
    var created = At(days).AddMinutes(db.PurchaseOrders.Local.Count * 10);
    var lines = items.Select(item =>
    {
        var p = catalog["DEMO-" + item.sku];
        return new PurchaseOrderLine { ProductId = p.Id, Sku = p.Sku, Name = p.Name, UnitPrice = p.Price, Quantity = item.quantity };
    }).ToList();
    db.PurchaseOrders.Add(new PurchaseOrder
    {
        ClientId = client.Id, CreatedAt = created, ReservedUntil = created.AddMinutes(10),
        WebpayStartedAt = created.AddSeconds(10), PaymentState = state,
        PaidAt = state == Paid ? created.AddMinutes(1) : null,
        AuthorizationCode = state == Paid ? $"{100000 + db.PurchaseOrders.Local.Count}" : null,
        // Todos los estados de esta muestra son finales, incluido Paid.
        ReservationReleasedAt = created.AddMinutes(1),
        Total = lines.Sum(l => l.Quantity * l.UnitPrice), Lines = lines
    });
}
Order(ana, 7, Paid, ("ARROZ", 4), ("LECHE", 2));
Order(bruno, 3, Paid, ("PAN", 3), ("AGUA", 5));
Order(ana, 2, Paid, ("MANZANA", 2), ("LECHE", 2));
Order(bruno, 1, Paid, ("ARROZ", 3), ("CHOCLO", 1));
Order(ana, 1, Paid, ("LECHE", 2), ("PAN", 1));
Order(bruno, 2, Cancelled, ("LAVALOZA", 2));
Order(ana, 1, NotCompleted, ("AVENA", 3));
await db.SaveChangesAsync();
var paid = db.PurchaseOrders.Where(o => o.PaymentState == Paid);
Console.WriteLine($"Corte {cutoff:yyyy-MM-dd} Chile. Productos {catalog.Count}, agotados {catalog.Values.Count(p => p.Stock == 0)}, bajo mínimo con stock {catalog.Values.Count(p => p.Stock > 0 && p.Stock < p.StockMin)}.");
Console.WriteLine($"Pedidos pagados {await paid.CountAsync()}, unidades {await paid.SelectMany(o => o.Lines).SumAsync(l => l.Quantity)}, ventas CLP {await paid.SumAsync(o => o.Total)}.");
await transaction.CommitAsync();
return 0;
