using Dumbo.Application.Abstractions;
using SkiaSharp;

namespace Dumbo.Application.Products;

/// <summary>
/// Uploaded file descriptor decoupled from ASP.NET; the underlying stream is opened only when read.
/// </summary>
public sealed record ImageUploadItem(string OriginalName, long Length, Func<Stream> OpenRead);

/// <summary>
/// Represents an image that passed validation and was persisted
/// </summary>
public sealed record UploadedImage(string FileName, string ImageUrl);

/// <summary>
/// Represents an image rejected during validation or persistence, with error metadata
/// </summary>
public sealed record RejectedImage(string OriginalName, string Code, string Reason);

/// <summary>
/// Aggregated result of processing a batch of image uploads
/// </summary>
public sealed record UploadImagesResult(IReadOnlyList<UploadedImage> Uploaded, IReadOnlyList<RejectedImage> Rejected);

/// <summary>
/// Uploads one or more product images. Each file is validated and persisted independently
/// so one invalid file does not block valid ones, and the result reports per-file outcomes.
/// </summary>
public sealed class UploadProductImagesUseCase(IProductImageStore store)
{
    public async Task<UploadImagesResult> ExecuteAsync(
        IReadOnlyList<ImageUploadItem> items, CancellationToken cancellationToken)
    {
        var uploaded = new List<UploadedImage>();
        var rejected = new List<RejectedImage>();

        foreach (var item in items)
        {
            var fileName = ProductImages.NormalizeFileName(item.OriginalName);
            if (fileName is null)
            {
                rejected.Add(new(item.OriginalName, "INVALID_IMAGE_NAME",
                    "El archivo debe tener extensión .jpg, .jpeg o .png y un nombre válido"));
                continue;
            }

            if (item.Length == 0)
            {
                rejected.Add(new(item.OriginalName, "EMPTY_IMAGE", "El archivo está vacío"));
                continue;
            }

            if (item.Length > ProductImages.MaxFileBytes)
            {
                rejected.Add(new(item.OriginalName, "IMAGE_TOO_LARGE", "La imagen supera el máximo de 2 MB"));
                continue;
            }

            var bytes = new byte[checked((int)item.Length)];
            await using var stream = item.OpenRead();
            var read = await stream.ReadAtLeastAsync(bytes, bytes.Length, false, cancellationToken);
            var expected = fileName.EndsWith(".png", StringComparison.Ordinal) ? ImageFormat.Png : ImageFormat.Jpeg;
            if (read != bytes.Length || !ValidImage(bytes, expected))
            {
                rejected.Add(new(item.OriginalName, "INVALID_IMAGE_CONTENT",
                    "El contenido no es una imagen JPG o PNG válida, o no coincide con la extensión del archivo"));
                continue;
            }

            using var content = new MemoryStream(bytes, writable: false);
            var outcome = await store.SaveAsync(fileName, content, cancellationToken);

            if (outcome == SaveImageOutcome.AlreadyExists)
                rejected.Add(new(item.OriginalName, "IMAGE_ALREADY_EXISTS",
                    $"Ya existe una imagen llamada '{fileName}'. Cambia el nombre del archivo y vuelve a subirla"));
            else
                uploaded.Add(new UploadedImage(fileName, ProductImages.ToUrl(fileName)));
        }

        return new UploadImagesResult(uploaded, rejected);
    }

    private static bool ValidImage(ReadOnlySpan<byte> bytes, ImageFormat expected)
    {
        if (ProductImages.DetectFormat(bytes) != expected) return false;
        if (expected == ImageFormat.Jpeg && !bytes.EndsWith(new byte[] { 0xff, 0xd9 })) return false;
        if (expected == ImageFormat.Png && !bytes.EndsWith(new byte[] { 73, 69, 78, 68, 174, 66, 96, 130 })) return false;
        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data);
        if (codec is null) return false;
        var info = codec.Info;
        // Bound decoded memory independently of the compressed upload limit.
        if (info.Width <= 0 || info.Height <= 0 || (long)info.Width * info.Height > 16_777_216) return false;
        using var bitmap = new SKBitmap(info.Width, info.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        return codec.GetPixels(bitmap.Info, bitmap.GetPixels()) == SKCodecResult.Success;
    }
}
