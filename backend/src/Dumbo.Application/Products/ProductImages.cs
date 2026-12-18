using System.Globalization;
using System.Text;

namespace Dumbo.Application.Products;

/// <summary>
/// Actual image format detected from file content rather than file extension
/// </summary>
public enum ImageFormat { Jpeg, Png }

/// <summary>
/// Product image rules. Images are uploaded separately; products and bulk import rows
/// store only a reference to an already-uploaded image (never an external URL).
/// </summary>
public static class ProductImages
{
    /// <summary>
    /// Public route under /api/ so traffic passes through the existing nginx proxy without extra config
    /// </summary>
    public const string UrlPrefix = "/api/media/products/";

    public const int MaxFileBytes = 2 * 1024 * 1024;
    public const int MaxFilesPerRequest = 10;
    private const int MaxFileNameLength = 100;

    public static string ToUrl(string fileName) => UrlPrefix + fileName;

    /// <summary>
    /// Extracts the file name from a <c>/api/media/products/&lt;name&gt;</c> reference. Returns
    /// <c>false</c> if the value does not match that exact format (for example, an external URL).
    /// </summary>
    public static bool TryGetFileName(string? url, out string fileName)
    {
        fileName = "";
        if (url is null || !url.StartsWith(UrlPrefix, StringComparison.Ordinal))
            return false;

        var candidate = url[UrlPrefix.Length..];
        if (!IsValidFileName(candidate))
            return false;

        fileName = candidate;
        return true;
    }

    /// <summary>
    /// Validates an already-normalized file name: lowercase ASCII letters, digits, or hyphens,
    /// with a <c>.jpg</c> or <c>.png</c> extension. Because it is strictly constrained, path
    /// separators and <c>..</c> segments are impossible, preventing path traversal.
    /// </summary>
    public static bool IsValidFileName(string name)
    {
        if (name.Length < 5 || name.Length > MaxFileNameLength)
            return false;
        if (!name.EndsWith(".jpg", StringComparison.Ordinal) && !name.EndsWith(".png", StringComparison.Ordinal))
            return false;

        var stem = name[..^4];
        if (stem[0] == '-' || stem[^1] == '-')
            return false;

        return stem.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-');
    }

    /// <summary>
    /// Converts an original file name into the normalized name used for storage and references
    /// (for example, "Leche Entera.JPG" -> "leche-entera.jpg"). Returns <c>null</c> if the
    /// extension is not <c>.jpg</c>, <c>.jpeg</c>, or <c>.png</c>, or if no valid characters
    /// remain. Also used to parse image references in bulk import rows.
    /// </summary>
    public static string? NormalizeFileName(string? original)
    {
        if (string.IsNullOrWhiteSpace(original))
            return null;

        // Some browsers send a full client path; keep only the file name portion
        var name = original.Trim().Replace('\\', '/');
        name = name[(name.LastIndexOf('/') + 1)..];

        var extension = Path.GetExtension(name).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => ".jpg",
            ".png" => ".png",
            _ => null
        };
        if (extension is null)
            return null;

        var builder = new StringBuilder();
        foreach (var character in RemoveDiacritics(Path.GetFileNameWithoutExtension(name)).ToLowerInvariant())
        {
            if (char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character))
                builder.Append(character);
            else if (builder.Length > 0 && builder[^1] != '-')
            // Collapse spaces and symbols into a single hyphen.
                builder.Append('-'); 
        }

        var stem = builder.ToString().Trim('-');
        if (stem.Length > MaxFileNameLength - extension.Length)
            stem = stem[..(MaxFileNameLength - extension.Length)].TrimEnd('-');

        return stem.Length == 0 ? null : stem + extension;
    }

    /// <summary>
    /// Detects JPEG or PNG from the leading file signature bytes. A text file renamed to
    /// <c>.png</c> will not pass this check.
    /// </summary>
    public static ImageFormat? DetectFormat(ReadOnlySpan<byte> header)
    {
        if (header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
            return ImageFormat.Jpeg;

        ReadOnlySpan<byte> png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (header.Length >= png.Length && header[..png.Length].SequenceEqual(png))
            return ImageFormat.Png;

        return null;
    }

    private static string RemoveDiacritics(string text)
    {
        var decomposed = text.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var character in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
                builder.Append(character);

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }
}