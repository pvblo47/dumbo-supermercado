using System.Globalization;
using System.Text;

namespace Dumbo.Application.Products;

/// <summary>
/// Closed lists of categories and units of measure.
/// Defined in code and exposed via <c>GET /api/products/options</c> so the frontend does not
/// duplicate them.
/// </summary>
public static class ProductOptions
{
    /// <summary>
    /// Includes all categories already used by the catalog and frontend so existing products stay
    /// covered, plus "Carnes" (per the SRS example).
    /// </summary>
    public static readonly IReadOnlyList<string> Categories =
    [
        "Frutas y verduras", "Lácteos", "Panadería", "Despensa",
        "Bebidas", "Congelados", "Hogar y limpieza", "Carnes"
    ];

    public static readonly IReadOnlyList<string> Units =
        ["Unidad", "Kilogramo", "Gramo", "Litro", "Mililitro", "Paquete"];

    /// <summary>
    /// Returns the canonical category name ignoring casing and diacritics
    /// (for example, "lacteos" -> "Lácteos"), or <c>null</c> if not in the list.
    /// </summary>
    public static string? ResolveCategory(string? value) => Resolve(Categories, value);

    /// <summary>
    /// Same as <see cref="ResolveCategory"/>, but for the unit of measure list.
    /// </summary>
    public static string? ResolveUnit(string? value) => Resolve(Units, value);

    private static string? Resolve(IReadOnlyList<string> options, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var key = Normalize(value);
        return options.FirstOrDefault(option => Normalize(option) == key);
    }

    // Strips diacritics and lowercases for tolerant matching (helpful during bulk imports,
    // where category names may be typed manually in a spreadsheet)
    private static string Normalize(string text)
    {
        var decomposed = text.Trim().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var character in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
                builder.Append(character);

        return builder.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }
}