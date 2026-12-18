using System.Text;
using ClosedXML.Excel;
using Dumbo.Application.Products.Import;
using Dumbo.Infrastructure.Imports;

namespace Dumbo.Api.Tests;

/// <summary>
/// Integration and unit tests covering CSV/Excel parsing in <see cref="ProductImportFileReader"/>
/// and official template generation in <see cref="ProductTemplateWriter"/>.
/// </summary>
public sealed class ProductImportFileReaderTests
{
    private static readonly string Header = string.Join(';', ProductImportTemplate.Headers);

    private static Task<ImportFileReadResult> ReadCsvAsync(byte[] bytes) =>
        new ProductImportFileReader().ReadAsync(new MemoryStream(bytes), ImportFileFormat.Csv, CancellationToken.None);

    // Prepends a UTF-8 BOM to simulate CSV exports produced with explicit Unicode encoding.
    private static byte[] Utf8Bom(string text) => [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text)];

    [Fact]
    public async Task A_semicolon_csv_with_bom_keeps_the_row_numbers_even_with_blank_lines()
    {
        var csv = $"{Header}\r\nA-1;Pan;;Panadería;;Unidad;1500;10;2;\r\n\r\nA-2;Leche;;Lácteos;;Litro;1190;5;1;\r\n";

        var result = await ReadCsvAsync(Utf8Bom(csv));

        Assert.Null(result.FileError);
        Assert.Equal([2, 4], result.Rows!.Select(row => row.RowNumber).ToArray());
        Assert.Equal("Lácteos", result.Rows![1].Cells[ProductImportTemplate.Category]);
    }

    [Fact]
    public async Task A_comma_csv_with_quoted_fields_is_read()
    {
        var header = string.Join(',', ProductImportTemplate.Headers);
        var csv = $"{header}\r\nA-1,\"Leche, \"\"light\"\"\",,Lacteos,,Litro,1190,5,1,\r\n";

        var result = await ReadCsvAsync(Encoding.UTF8.GetBytes(csv));

        var cells = Assert.Single(result.Rows!).Cells;
        Assert.Equal("Leche, \"light\"", cells[ProductImportTemplate.Name]);
        Assert.Equal("1190", cells[ProductImportTemplate.Price]);
    }

    [Fact]
    public async Task A_csv_saved_by_excel_in_latin1_keeps_its_accents()
    {
        var csv = $"{Header}\r\nA-1;Ñandú;;Lácteos;;Litro;1190;5;1;\r\n";

        var result = await ReadCsvAsync(Encoding.Latin1.GetBytes(csv));

        var cells = Assert.Single(result.Rows!).Cells;
        Assert.Equal("Ñandú", cells[ProductImportTemplate.Name]);
        Assert.Equal("Lácteos", cells[ProductImportTemplate.Category]);
    }

    [Fact]
    public async Task Wrong_or_reordered_headers_are_a_file_error()
    {
        var wrong = await ReadCsvAsync(Encoding.UTF8.GetBytes("SKU;Producto;Precio\r\nA-1;Pan;1500\r\n"));
        var reordered = await ReadCsvAsync(Encoding.UTF8.GetBytes(
            string.Join(';', ProductImportTemplate.Headers.Reverse()) + "\r\n"));

        Assert.Contains("encabezados", wrong.FileError);
        Assert.Contains("encabezados", reordered.FileError);
    }

    [Fact]
    public async Task Unclosed_quotes_and_empty_files_are_file_errors()
    {
        var unclosed = await ReadCsvAsync(Encoding.UTF8.GetBytes($"{Header}\r\nA-1;\"Pan;;;;;;;;\r\n"));
        var empty = await ReadCsvAsync([]);

        Assert.Contains("comillas", unclosed.FileError);
        Assert.Contains("vacío", empty.FileError);
    }

    [Fact]
    public async Task Cells_beyond_the_template_columns_are_flagged()
    {
        var csv = $"{Header}\r\nA-1;Pan;;Panadería;;Unidad;1500;10;2;;sobra\r\n";

        var result = await ReadCsvAsync(Encoding.UTF8.GetBytes(csv));

        Assert.True(Assert.Single(result.Rows!).HasExtraCells);
    }

    [Fact]
    public async Task More_than_the_maximum_number_of_products_is_a_file_error()
    {
        var lines = Enumerable.Range(1, ProductImportTemplate.MaxRows + 1).Select(n => $"A-{n};Pan;;Panadería;;Unidad;1500;10;2;");
        var csv = Header + "\r\n" + string.Join("\r\n", lines);

        var result = await ReadCsvAsync(Encoding.UTF8.GetBytes(csv));

        Assert.Contains("máximo", result.FileError);
    }

    [Fact]
    public async Task An_excel_file_is_read_with_numbers_as_plain_text_and_the_real_row_numbers()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Productos");
        for (var column = 0; column < ProductImportTemplate.Headers.Count; column++)
            sheet.Cell(1, column + 1).Value = ProductImportTemplate.Headers[column];

        // Row 2 is populated, row 3 is left blank, and row 4 stores numeric cells as native Excel numbers.
        sheet.Cell(2, 1).Value = "A-1";
        sheet.Cell(2, 2).Value = "Pan";
        sheet.Cell(4, 1).Value = "A-2";
        sheet.Cell(4, 7).Value = 1890;
        sheet.Cell(4, 8).Value = 5;
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);

        var result = await new ProductImportFileReader().ReadAsync(
            new MemoryStream(stream.ToArray()), ImportFileFormat.Xlsx, CancellationToken.None);

        Assert.Null(result.FileError);
        Assert.Equal([2, 4], result.Rows!.Select(row => row.RowNumber).ToArray());
        Assert.Equal("1890", result.Rows![1].Cells[ProductImportTemplate.Price]);
        Assert.Equal("5", result.Rows![1].Cells[ProductImportTemplate.Stock]);
    }

    [Fact]
    public async Task A_file_that_is_not_a_real_excel_is_a_file_error_not_a_crash()
    {
        var result = await new ProductImportFileReader().ReadAsync(
            new MemoryStream("no soy un excel"u8.ToArray()), ImportFileFormat.Xlsx, CancellationToken.None);

        Assert.Contains("Excel", result.FileError);
    }

    [Theory]
    [InlineData(ImportFileFormat.Xlsx)]
    [InlineData(ImportFileFormat.Csv)]
    public async Task The_official_template_is_accepted_by_the_reader_and_has_no_products(ImportFileFormat format)
    {
        var template = new ProductTemplateWriter().Write(format);

        var result = await new ProductImportFileReader().ReadAsync(
            new MemoryStream(template), format, CancellationToken.None);

        Assert.Null(result.FileError);
        Assert.Empty(result.Rows!);
    }
}