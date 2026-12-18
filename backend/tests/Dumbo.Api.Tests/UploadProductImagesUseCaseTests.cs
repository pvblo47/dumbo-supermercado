using Dumbo.Application.Products;

namespace Dumbo.Api.Tests;

/// <summary>
/// Unit tests for image upload: file name normalization, real content detection, limits, and duplicate rejection
/// </summary>
public sealed class UploadProductImagesUseCaseTests
{
    private static readonly byte[] Png = ImageSamples.Create(false);
    private static readonly byte[] Jpeg = ImageSamples.Create(true);

    [Fact]
    public async Task Rejects_truncated_images_and_invalid_frames_without_losing_valid_files()
    {
        var result = await UploadAsync(new FakeProductImageStore(),
            Item("broken.png", Png[..16]), Item("short.jpg", Jpeg[..^4]),
            Item("bad.png", [.. Png[..8], .. Png[^12..]]), Item("ok.jpg", Jpeg));
        Assert.Equal(3, result.Rejected.Count);
        Assert.Equal("ok.jpg", Assert.Single(result.Uploaded).FileName);
    }

    private static ImageUploadItem Item(string name, byte[] bytes) =>
        new(name, bytes.Length, () => new MemoryStream(bytes));

    private static Task<UploadImagesResult> UploadAsync(FakeProductImageStore store, params ImageUploadItem[] items) =>
        new UploadProductImagesUseCase(store).ExecuteAsync(items, CancellationToken.None);

    [Fact]
    public async Task A_valid_image_is_stored_with_a_normalized_name()
    {
        var store = new FakeProductImageStore();

        var result = await UploadAsync(store, Item("Leche Entera.JPG", Jpeg));

        var uploaded = Assert.Single(result.Uploaded);
        Assert.Equal("leche-entera.jpg", uploaded.FileName);
        Assert.Equal("/api/media/products/leche-entera.jpg", uploaded.ImageUrl);
        Assert.Empty(result.Rejected);
        Assert.True(await store.ExistsAsync("leche-entera.jpg", CancellationToken.None));
    }

    [Fact]
    public async Task Unsupported_names_and_fake_content_are_rejected()
    {
        var result = await UploadAsync(new FakeProductImageStore(),
            Item("foto.gif", Png),
            Item("falsa.png", "esto es texto"u8.ToArray()),
            Item("cruzada.jpg", Png)); // PNG content with a .jpg extension

        Assert.Empty(result.Uploaded);
        Assert.Equal(
            ["INVALID_IMAGE_NAME", "INVALID_IMAGE_CONTENT", "INVALID_IMAGE_CONTENT"],
            result.Rejected.Select(rejected => rejected.Code).ToArray());
    }

    [Fact]
    public async Task Empty_and_oversized_files_are_rejected()
    {
        var oversized = new ImageUploadItem("grande.png", ProductImages.MaxFileBytes + 1, () => new MemoryStream(Png));

        var result = await UploadAsync(new FakeProductImageStore(), Item("vacia.png", []), oversized);

        Assert.Equal(["EMPTY_IMAGE", "IMAGE_TOO_LARGE"], result.Rejected.Select(rejected => rejected.Code).ToArray());
    }

    [Fact]
    public async Task An_existing_name_is_never_overwritten_and_does_not_block_the_other_files()
    {
        var store = new FakeProductImageStore("pan.png");

        var result = await UploadAsync(store, Item("Pan.PNG", Png), Item("queso.png", Png));

        Assert.Equal("queso.png", Assert.Single(result.Uploaded).FileName);
        Assert.Equal("IMAGE_ALREADY_EXISTS", Assert.Single(result.Rejected).Code);
    }

    [Fact]
    public async Task The_same_name_twice_in_one_request_is_stored_once()
    {
        var result = await UploadAsync(new FakeProductImageStore(), Item("pan.png", Png), Item("PAN.png", Png));

        Assert.Single(result.Uploaded);
        Assert.Equal("IMAGE_ALREADY_EXISTS", Assert.Single(result.Rejected).Code);
    }
}
