using Dumbo.Application.Products;

namespace Dumbo.Api.Tests;

/// <summary>
/// Unit tests for product image file names, URL references, and format detection
/// </summary>
public sealed class ProductImagesTests
{
    [Theory]
    [InlineData("Leche Entera.JPG", "leche-entera.jpg")]
    [InlineData("ñandú  rojo (1).jpeg", "nandu-rojo-1.jpg")]
    [InlineData("C:\\fotos\\Manzana_Roja.PNG", "manzana-roja.png")]
    [InlineData("  --pan--.png", "pan.png")]
    [InlineData("../../secreto.png", "secreto.png")]
    public void File_names_are_normalized(string original, string expected) =>
        Assert.Equal(expected, ProductImages.NormalizeFileName(original));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("foto.gif")]
    [InlineData("documento")]
    [InlineData(".png")]
    [InlineData("###.jpg")]
    public void Names_without_a_valid_extension_or_text_are_rejected(string? original) =>
        Assert.Null(ProductImages.NormalizeFileName(original));

    [Fact]
    public void A_normalized_name_is_always_a_valid_stored_name() =>
        Assert.True(ProductImages.IsValidFileName(ProductImages.NormalizeFileName(new string('a', 300) + ".PNG")!));

    [Fact]
    public void Only_references_with_the_exact_format_resolve_to_a_file_name()
    {
        Assert.True(ProductImages.TryGetFileName("/api/media/products/pan.jpg", out var name));
        Assert.Equal("pan.jpg", name);

        Assert.False(ProductImages.TryGetFileName("https://cdn.example.cl/pan.jpg", out _));
        Assert.False(ProductImages.TryGetFileName("/api/media/products/../pan.jpg", out _));
        Assert.False(ProductImages.TryGetFileName("/api/media/products/Pan.JPG", out _));
        Assert.False(ProductImages.TryGetFileName(null, out _));
    }

    [Fact]
    public void The_format_is_detected_from_the_content()
    {
        Assert.Equal(ImageFormat.Jpeg, ProductImages.DetectFormat([0xFF, 0xD8, 0xFF, 0xE0, 0x00]));
        Assert.Equal(ImageFormat.Png, ProductImages.DetectFormat([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00]));
        Assert.Null(ProductImages.DetectFormat("hola, esto es texto"u8));
        Assert.Null(ProductImages.DetectFormat([]));
    }
}