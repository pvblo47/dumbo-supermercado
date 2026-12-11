using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using Dumbo.Application.Products.Import;
using static Dumbo.Application.Products.Import.ProductImportTemplate;

namespace Dumbo.Infrastructure.Imports;

/// <summary>
/// Reads RF-004 bulk-import files from <c>.xlsx</c> (first worksheet) or <c>.csv</c> and yields
/// normalized text rows. Validates headers and skips completely blank rows; domain and row
/// business rules are enforced downstream by the validation use case.
/// </summary>
public sealed class ProductImportFileReader : IProductImportFileReader
{
    // Upper bound on scanned worksheet rows to avoid processing spreadsheets styled down to the row limit.
    private const int MaxScannedRows = 50_000;

    public async Task<ImportFileReadResult> ReadAsync(
        Stream content, ImportFileFormat format, CancellationToken cancellationToken)
    {
        // Buffer the upload stream into memory so ClosedXML or byte-level encoding detection can seek freely.
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        buffer.Position = 0;

        return format == ImportFileFormat.Xlsx ? ReadXlsx(buffer) : ReadCsv(buffer.ToArray());
    }

    private static ImportFileReadResult ReadXlsx(MemoryStream buffer)
    {
        try
        {
            using var workbook = new XLWorkbook(buffer);
            var sheet = workbook.Worksheets.FirstOrDefault();
            if (sheet is null)
                return ImportFileReadResult.Failure("El archivo Excel no tiene hojas");

            var lastRow = sheet.LastRowUsed()?.RowNumber() ?? 0;
            var lastColumn = sheet.LastColumnUsed()?.ColumnNumber() ?? 0;
            if (lastRow == 0)
                return ImportFileReadResult.Failure("El archivo está vacío");
            if (lastRow > MaxScannedRows)
                return ImportFileReadResult.Failure(
                    "El archivo tiene demasiadas filas usadas. Elimina las filas vacías con formato y vuelve a subirlo");

            // Row 1 is always expected to contain the template column headers.
            var headers = Enumerable.Range(1, Math.Max(lastColumn, 1))
                .Select(column => ReadCell(sheet.Cell(1, column))).ToList();
            var headerError = CheckHeaders(headers);
            if (headerError is not null)
                return ImportFileReadResult.Failure(headerError);

            var rows = new List<ImportRow>();
            for (var row = 2; row <= lastRow; row++)
            {
                var cells = Enumerable.Range(1, Headers.Count)
                    .Select(column => ReadCell(sheet.Cell(row, column))).ToArray();
                // Flag any populated cells beyond the expected template columns so the use case can report them.
                var extra = Enumerable.Range(Headers.Count + 1, Math.Max(lastColumn - Headers.Count, 0))
                    .Any(column => ReadCell(sheet.Cell(row, column)).Length > 0);

                if (!extra && cells.All(cell => cell.Length == 0))
                    continue;
                if (rows.Count >= MaxRows)
                    return ImportFileReadResult.Failure($"El archivo supera el máximo de {MaxRows} productos por carga");

                rows.Add(new ImportRow(row, cells, extra));
            }

            return ImportFileReadResult.Success(rows);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Prevent corrupt or non-XLSX payloads from surfacing as unhandled 500 server errors.
            return ImportFileReadResult.Failure("El archivo no es un Excel (.xlsx) válido o está dañado");
        }
    }

    // Extracts raw unformatted numeric values (e.g., a cell displayed as "1.890" yields "1890")
    // using an invariant decimal point, or trims string values.
    private static string ReadCell(IXLCell cell)
    {
        if (cell.IsEmpty())
            return "";

        return cell.DataType == XLDataType.Number
            ? cell.GetDouble().ToString("0.################", CultureInfo.InvariantCulture)
            : cell.GetString().Trim();
    }

    private static ImportFileReadResult ReadCsv(byte[] bytes)
    {
        var text = DecodeText(bytes);
        var records = CsvParser.Parse(text, CsvParser.DetectDelimiter(text), out var unterminatedQuote);
        if (unterminatedQuote)
            return ImportFileReadResult.Failure("El archivo CSV tiene comillas sin cerrar");
        if (records.Count == 0 || records.All(IsBlank))
            return ImportFileReadResult.Failure("El archivo está vacío");

        var headerError = CheckHeaders(records[0]);
        if (headerError is not null)
            return ImportFileReadResult.Failure(headerError);

        var rows = new List<ImportRow>();
        for (var i = 1; i < records.Count; i++)
        {
            var fields = records[i];
            var extra = fields.Skip(Headers.Count).Any(field => field.Trim().Length > 0);
            var cells = Enumerable.Range(0, Headers.Count)
                .Select(column => column < fields.Length ? fields[column].Trim() : "").ToArray();

            if (!extra && cells.All(cell => cell.Length == 0))
                continue;
            if (rows.Count >= MaxRows)
                return ImportFileReadResult.Failure($"El archivo supera el máximo de {MaxRows} productos por carga");

            // Use 1-based spreadsheet row numbering (header = row 1, first data record = row 2).
            rows.Add(new ImportRow(i + 1, cells, extra));
        }

        return ImportFileReadResult.Success(rows);
    }

    private static bool IsBlank(string[] fields) => fields.All(field => field.Trim().Length == 0);

    private static string DecodeText(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);

        try
        {
            return new UTF8Encoding(false, true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(bytes);
        }
    }
}