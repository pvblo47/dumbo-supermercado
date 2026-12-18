using System.Globalization;
using System.Text;

namespace Dumbo.Application.Products;

/// <summary>
/// Unicode string normalization helper used for accent- and case-insensitive comparisons
/// across product metadata (such as option lookups, category/unit resolution, and headers).
/// </summary>
internal static class TextNormalization
{
    /// <summary>
    /// Folds <paramref name="text"/> into a trimmed, accent-stripped, lowercase form.
    /// Decomposes characters into <see cref="NormalizationForm.FormD"/> to discard combining
    /// diacritical marks (<see cref="UnicodeCategory.NonSpacingMark"/>), recomposes into
    /// <see cref="NormalizationForm.FormC"/>, and converts to invariant lowercase.
    /// </summary>
    public static string Fold(string text)
    {
        // Decompose into base characters plus combining marks (FormD) so diacritics can be filtered out.
        var decomposed = text.Trim().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var character in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
                builder.Append(character);

        return builder.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }
}