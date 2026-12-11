using Dumbo.Application.Abstractions;

namespace Dumbo.Application.Products.Import;

public enum ProductImportOutcome { Imported, HasErrors, InvalidFile }

/// <summary>
/// Result of confirming a bulk import: how many products were persisted, or the error report
/// </summary>
public sealed record ProductImportResult(
    ProductImportOutcome Outcome, int ImportedCount, ProductImportReport? Report, string? FileError);

/// <summary>
/// Confirms a bulk import: re-validates the ENTIRE file and, only when there are zero errors,
/// persists the full batch in a single transaction. If any error occurs, nothing is saved.
/// </summary>
public sealed class ImportProductsUseCase(ValidateProductImportUseCase validator, IProductBatchStore store)
{
    // A second pass handles an SKU collision between validation and persistence.
    private const int MaxAttempts = 2;

    public async Task<ProductImportResult> ExecuteAsync(
        Stream content, ImportFileFormat format, CancellationToken cancellationToken)
    {
        // The stream is re-read on each attempt, so buffer it once in memory.
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);

        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            buffer.Position = 0;
            var report = await validator.ExecuteAsync(buffer, format, cancellationToken);

            if (report.Outcome == ImportValidationOutcome.InvalidFile)
                return new ProductImportResult(ProductImportOutcome.InvalidFile, 0, null, report.FileError);
            if (report.Outcome == ImportValidationOutcome.HasErrors)
                return new ProductImportResult(ProductImportOutcome.HasErrors, 0, report, null);

            if (await store.AddRangeAsync(report.Products, cancellationToken))
                return new ProductImportResult(ProductImportOutcome.Imported, report.Products.Count, null, null);

            // Another user created one of the SKUs just now; re-validate so we can report the exact row.
        }

        throw new InvalidOperationException("Failed to persist the product batch after re-validation.");
    }
}