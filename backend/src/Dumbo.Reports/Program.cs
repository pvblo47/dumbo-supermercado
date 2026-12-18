using Dumbo.Infrastructure.Persistence;
using Dumbo.Reports;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateApplicationBuilder(args);
foreach (var name in new[] { "Dumbo", "Reports" })
    if (string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString(name)))
        throw new InvalidOperationException($"Falta la conexión 'ConnectionStrings:{name}' del worker de reportes.");

builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning);
builder.Services.AddDbContext<DumboDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Dumbo")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<ReportSource>();
builder.Services.AddScoped<ReportPublisher>();

if (args.Contains("--ahora"))
{
    using var once = builder.Build();
    await using var scope = once.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<ReportPublisher>().PublishAsync(manual: true, CancellationToken.None);
    return;
}

builder.Services.AddHostedService<DailyReportWorker>();
await builder.Build().RunAsync();
