using Dumbo.Application.Abstractions;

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

            // Extensions can be spoofed by the uploader; validate the actual file signature bytes.
            var header = new byte[8];
            int read;
            await using (var stream = item.OpenRead())
                read = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);

            var format = ProductImages.DetectFormat(header.AsSpan(0, read));
            var expected = fileName.EndsWith(".png", StringComparison.Ordinal) ? ImageFormat.Png : ImageFormat.Jpeg;
            if (format != expected)
            {
                rejected.Add(new(item.OriginalName, "INVALID_IMAGE_CONTENT",
                    "El contenido no es una imagen JPG o PNG válida, o no coincide con la extensión del archivo"));
                continue;
            }

            SaveImageOutcome outcome;
            await using (var content = item.OpenRead())
                outcome = await store.SaveAsync(fileName, content, cancellationToken);

            if (outcome == SaveImageOutcome.AlreadyExists)
                rejected.Add(new(item.OriginalName, "IMAGE_ALREADY_EXISTS",
                    $"Ya existe una imagen llamada '{fileName}'. Cambia el nombre del archivo y vuelve a subirla"));
            else
                uploaded.Add(new UploadedImage(fileName, ProductImages.ToUrl(fileName)));
        }

        return new UploadImagesResult(uploaded, rejected);
    }
}