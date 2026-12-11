using Dumbo.Application.Abstractions;

namespace Dumbo.Api.Tests;

/// <summary>
/// In-memory image store for tests without touching the file system
/// </summary>
internal sealed class FakeProductImageStore(params string[] existing) : IProductImageStore
{
    private readonly HashSet<string> names = [.. existing];

    public Task<SaveImageOutcome> SaveAsync(string fileName, Stream content, CancellationToken cancellationToken) =>
        Task.FromResult(names.Add(fileName) ? SaveImageOutcome.Saved : SaveImageOutcome.AlreadyExists);

    public Task<bool> ExistsAsync(string fileName, CancellationToken cancellationToken) =>
        Task.FromResult(names.Contains(fileName));
}