using SkiaSharp;

namespace Dumbo.Api.Tests;

internal static class ImageSamples
{
    public static byte[] Create(bool jpeg)
    {
        using var image = new SKBitmap(2, 2);
        image.Erase(SKColors.Green);
        using var encoded = image.Encode(jpeg ? SKEncodedImageFormat.Jpeg : SKEncodedImageFormat.Png, 90);
        return encoded.ToArray();
    }
}
