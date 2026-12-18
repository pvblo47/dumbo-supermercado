using System.Text.Json;

namespace Dumbo.Application.Abstractions;

public enum ReportKind { Summary, Products, Categories, Stock }

public interface IReportReader
{
    Task<JsonElement?> ReadAsync(ReportKind kind, DateOnly? from, DateOnly? to,
        string? category, CancellationToken cancellationToken);
}
