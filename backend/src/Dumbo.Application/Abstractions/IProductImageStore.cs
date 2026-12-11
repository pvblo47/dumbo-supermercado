namespace Dumbo.Application.Abstractions;

/// <summary>
/// Outcome of attempting to persist an uploaded product image
/// </summary>
public enum SaveImageOutcome { Saved, AlreadyExists }

/// <summary>
/// Storage abstraction for product images uploaded by staff
/// </summary>
public interface IProductImageStore
{
    /// <summary>
    /// Saves the image under the given normalized <paramref name="fileName"/>. Never overwrites:
    /// returns <see cref="SaveImageOutcome.AlreadyExists"/> if the file already exists, including
    /// under concurrent uploads.
    /// </summary>
    Task<SaveImageOutcome> SaveAsync(string fileName, Stream content, CancellationToken cancellationToken);

    /// <summary>
    /// Returns whether an image with the specified normalized file name already exists
    /// </summary>
    Task<bool> ExistsAsync(string fileName, CancellationToken cancellationToken);
}