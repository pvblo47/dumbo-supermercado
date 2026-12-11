using Dumbo.Application.Products.Import;

namespace Dumbo.Api.Contracts;

/// <summary>
/// Validation report for a bulk import file. <c>Valid</c> is true only when there are zero errors;
/// in that case, <c>ProductCount</c> is how many products would be added to the catalog.
/// </summary>
public sealed record ProductImportValidationResponse(
    bool Valid, int TotalRows, int ProductCount, int TotalErrors, IReadOnlyList<ImportRowError> Errors)
{
    public static ProductImportValidationResponse From(ProductImportReport report) => new(
        report.Outcome == ImportValidationOutcome.Valid, report.TotalRows,
        report.Products.Count, report.TotalErrors, report.Errors);
}

/// <summary>Response for confirming a bulk import: how many products were added to the catalog.</summary>
public sealed record ProductImportResultResponse(int Imported);