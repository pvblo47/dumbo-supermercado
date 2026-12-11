using Dumbo.Application.Abstractions;
using Dumbo.Application.Products;

namespace Dumbo.Infrastructure.Media;

/// <summary>
/// Persists product images as files inside a configured directory (backed by a volume in production)
/// </summary>
internal sealed class FileSystemProductImageStore(ProductImageSettings settings) : IProductImageStore
{
    public async Task<SaveImageOutcome> SaveAsync(string fileName, Stream content, CancellationToken cancellationToken)
    {
        var target = ResolvePath(fileName);
        Directory.CreateDirectory(settings.RootPath);
        if (File.Exists(target))
            return SaveImageOutcome.AlreadyExists;

        // Write to a temporary file first and move without overwriting so readers never see a
        // partially written file and concurrent uploads for the same name cannot clobber each other.
        var temporary = Path.Combine(settings.RootPath, $".{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var output = new FileStream(
                temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
                await content.CopyToAsync(output, cancellationToken);

            File.Move(temporary, target, overwrite: false);
            return SaveImageOutcome.Saved;
        }
        catch (IOException) when (File.Exists(target))
        {
            return SaveImageOutcome.AlreadyExists;
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    public Task<bool> ExistsAsync(string fileName, CancellationToken cancellationToken) =>
        Task.FromResult(File.Exists(ResolvePath(fileName)));

    // Defense in depth: even when the file name was already validated, ensure the resolved target
    // stays strictly under the configured image root directory before touching the file system.
    private string ResolvePath(string fileName)
    {
        if (!ProductImages.IsValidFileName(fileName))
            throw new ArgumentException("Nombre de imagen no válido.", nameof(fileName));

        var root = Path.GetFullPath(settings.RootPath);
        var path = Path.GetFullPath(Path.Combine(root, fileName));
        if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new ArgumentException("Nombre de imagen no válido.", nameof(fileName));

        return path;
    }
}