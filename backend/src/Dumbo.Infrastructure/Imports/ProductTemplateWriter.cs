using System.Text;
using ClosedXML.Excel;
using Dumbo.Application.Products;
using Dumbo.Application.Products.Import;
using static Dumbo.Application.Products.Import.ProductImportTemplate;

namespace Dumbo.Infrastructure.Imports;

/// <summary>
/// Generates the official downloadable RF-004 bulk-import template in <c>.xlsx</c> or <c>.csv</c> format.
/// </summary>
public sealed class ProductTemplateWriter : IProductTemplateWriter
{
    public byte[] Write(ImportFileFormat format) => format == ImportFileFormat.Xlsx ? WriteXlsx() : WriteCsv();

    // Includes a UTF-8 BOM so Excel renders accented characters properly, and uses semicolons
    // to match the default CSV separator in Spanish-locale Excel installations.
    private static byte[] WriteCsv() =>
    [
        .. Encoding.UTF8.GetPreamble(),
        .. Encoding.UTF8.GetBytes(string.Join(';', Headers) + "\r\n")
    ];

    private static byte[] WriteXlsx()
    {
        using var workbook = new XLWorkbook();

        // "Productos" worksheet: contains only the header row so uploading an unmodified template
        // does not accidentally import sample products.
        var sheet = workbook.Worksheets.Add("Productos");
        for (var column = 0; column < Headers.Count; column++)
        {
            var cell = sheet.Cell(1, column + 1);
            cell.Value = Headers[column];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#E3F1E1");
            sheet.Column(column + 1).Width = 18;
        }

        // Format SKU and Image columns as plain text (@) so Excel preserves leading zeros (e.g., "00123").
        sheet.Column(Sku + 1).Style.NumberFormat.Format = "@";
        sheet.Column(Image + 1).Style.NumberFormat.Format = "@";
        sheet.SheetView.FreezeRows(1);

        // Secondary worksheet documenting per-column rules and allowed domain values for users.
        var help = workbook.Worksheets.Add("Instrucciones");
        var lines = new (string Column, string Rule)[]
        {
            ("SKU", "Obligatorio. Único. Letras sin tilde, números, guion, guion bajo y punto. Máx. 80."),
            ("Nombre", "Obligatorio. Máx. 200."),
            ("Descripcion", "Opcional. Máx. 2000."),
            ("Categoria", $"Obligatoria. Una de: {string.Join(", ", ProductOptions.Categories)}."),
            ("Presentacion", "Opcional (si se omite se usa la unidad de medida). Máx. 100."),
            ("UnidadMedida", $"Obligatoria. Una de: {string.Join(", ", ProductOptions.Units)}."),
            ("Precio", "Obligatorio. Pesos chilenos enteros, mayor a 0, sin separador de miles ni decimales."),
            ("StockInicial", "Obligatorio. Número entero mayor o igual a 0."),
            ("StockMinimo", "Obligatorio. Número entero mayor o igual a 0."),
            ("Imagen", "Opcional. Nombre de una imagen JPG o PNG que ya subiste (por ejemplo leche-entera.jpg).")
        };

        help.Cell(1, 1).Value = "Columna";
        help.Cell(1, 2).Value = "Regla";
        help.Row(1).Style.Font.Bold = true;
        for (var i = 0; i < lines.Length; i++)
        {
            help.Cell(i + 2, 1).Value = lines[i].Column;
            help.Cell(i + 2, 2).Value = lines[i].Rule;
        }

        help.Cell(lines.Length + 4, 1).Value =
            $"No cambies los encabezados. Máximo {MaxRows} productos y 5 MB por archivo. Si una fila tiene un error, no se guarda nada: corrígelo y vuelve a subir el archivo.";
        help.Column(1).Width = 18;
        help.Column(2).Width = 100;

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}