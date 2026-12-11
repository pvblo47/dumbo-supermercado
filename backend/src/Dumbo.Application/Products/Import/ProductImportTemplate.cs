using Dumbo.Application.Abstractions;

namespace Dumbo.Application.Products.Import;

/// <summary>
/// Supported file formats for bulk product imports and template downloads.
/// </summary>
public enum ImportFileFormat { Xlsx, Csv }

/// <summary>
/// A single parsed data row from an import file, normalized to string cells.
/// <see cref="RowNumber"/> is 1-based as displayed in spreadsheet software (where row 1 is the header).
/// <see cref="HasExtraCells"/> indicates non-empty data beyond the expected template columns.
/// </summary>
public sealed record ImportRow(int RowNumber, IReadOnlyList<string> Cells, bool HasExtraCells);

/// <summary>
/// Outcome of reading an import file: either the parsed data rows or a file-level error
/// (never both).
/// </summary>
public sealed record ImportFileReadResult(IReadOnlyList<ImportRow>? Rows, string? FileError)
{
    public static ImportFileReadResult Success(IReadOnlyList<ImportRow> rows) => new(rows, null);
    public static ImportFileReadResult Failure(string error) => new(null, error);
}

/// <summary>
/// Reads an <c>.xlsx</c> or <c>.csv</c> stream, validates its column headers against the official
/// template, and yields raw text rows.
/// </summary>
public interface IProductImportFileReader
{
    Task<ImportFileReadResult> ReadAsync(Stream content, ImportFileFormat format, CancellationToken cancellationToken);
}

/// <summary>
/// Generates the official downloadable bulk-import template file in the requested format.
/// </summary>
public interface IProductTemplateWriter
{
    byte[] Write(ImportFileFormat format);
}

/// <summary>
/// RF-004 specification for the official bulk product import template: exact column layout,
/// file/row limits, MIME types, and header validation rules.
/// </summary>
public static class ProductImportTemplate
{
    /// <summary>
    /// Maximum allowed upload size in bytes (5 MB)
    /// </summary>
    public const int MaxFileBytes = 5 * 1024 * 1024;

    /// <summary>
    /// Maximum number of data rows permitted in a single import file
    /// </summary>
    public const int MaxRows = 2000;

    /// <summary>
    /// Cap on row-level validation errors returned in a single response
    /// </summary>
    public const int MaxReportedErrors = 200;

    // Zero-based column indices matching the official template layout.
    public const int Sku = 0, Name = 1, Description = 2, Category = 3, Presentation = 4,
        Unit = 5, Price = 6, Stock = 7, StockMin = 8, Image = 9;

    /// <summary>
    /// Canonical column headers expected in row 1 of the import file.
    /// </summary>
    public static readonly IReadOnlyList<string> Headers =
    [
        "SKU", "Nombre", "Descripcion", "Categoria", "Presentacion",
        "UnidadMedida", "Precio", "StockInicial", "StockMinimo", "Imagen"
    ];

    /// <summary>
    /// Resolves the <see cref="ImportFileFormat"/> from a file name extension (<c>.xlsx</c> or <c>.csv</c>).
    /// </summary>
    public static bool TryGetFormat(string? fileName, out ImportFileFormat format)
    {
        format = default;
        switch (Path.GetExtension(fileName ?? "").ToLowerInvariant())
        {
            case ".xlsx": format = ImportFileFormat.Xlsx; return true;
            case ".csv": format = ImportFileFormat.Csv; return true;
            default: return false;
        }
    }

    /// <summary>
    /// Parses a format query parameter such as <c>"xlsx"</c> or <c>".csv"</c> into an <see cref="ImportFileFormat"/>.
    /// </summary>
    public static bool TryParseFormat(string? value, out ImportFileFormat format) =>
        TryGetFormat("x." + (value ?? "").Trim().TrimStart('.'), out format);

    /// <summary>
    /// Returns the HTTP <c>Content-Type</c> header value corresponding to <paramref name="format"/>.
    /// </summary>
    public static string ContentType(ImportFileFormat format) => format == ImportFileFormat.Xlsx
        ? "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
        : "text/csv; charset=utf-8";

    /// <summary>
    /// Returns the default download file name for the official template in <paramref name="format"/>.
    /// </summary>
    public static string TemplateFileName(ImportFileFormat format) =>
        format == ImportFileFormat.Xlsx ? "plantilla-productos.xlsx" : "plantilla-productos.csv";

    /// <summary>
    /// Validates the file's header row against <see cref="Headers"/> using accent- and case-insensitive
    /// comparison, ignoring trailing blank columns. Returns <c>null</c> if valid, or a user-facing
    /// error message otherwise.
    /// </summary>
    public static string? CheckHeaders(IReadOnlyList<string> found)
    {
        // Fold headers for accent/case-insensitive matching and strip trailing empty columns
        // commonly exported by spreadsheet editors.
        var actual = found.Select(TextNormalization.Fold).ToList();
        while (actual.Count > 0 && actual[^1].Length == 0)
            actual.RemoveAt(actual.Count - 1);

        return actual.SequenceEqual(Headers.Select(TextNormalization.Fold))
            ? null
            : $"Los encabezados del archivo no coinciden con la plantilla. Descarga la plantilla oficial; se esperaba: {string.Join(", ", Headers)}";
    }
}