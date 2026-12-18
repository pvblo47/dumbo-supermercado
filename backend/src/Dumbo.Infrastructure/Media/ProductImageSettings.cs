namespace Dumbo.Infrastructure.Media;

/// <summary>
/// Directory where product images are stored (configured via <c>ProductImages:Path</c>)
/// </summary>
public sealed record ProductImageSettings(string RootPath);