using Dumbo.Application.Products.Import;

namespace Dumbo.Api.Contracts;

/// <summary>
/// API response contract for bulk-import file validation. <c>Valid</c> is <c>true</c> only when
/// zero errors are found, in which case <c>ProductCount</c> reports how many products would be
/// added to the catalog.
/// </summary>
public sealed record ProductImportValidationResponse(
    bool Valid, int TotalRows, int ProductCount, int TotalErrors, IReadOnlyList<ImportRowError> Errors);