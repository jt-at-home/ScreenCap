using SkiaSharp;

namespace ScreenCap.Tests;

internal static class TestImages
{
    /// <summary>
    /// A 2x2 PNG: red, lime in the top row; blue, white in the bottom row.
    /// </summary>
    public static byte[] Create2x2Png()
    {
        using var bitmap = new SKBitmap(2, 2);
        bitmap.SetPixel(0, 0, SKColors.Red);
        bitmap.SetPixel(1, 0, SKColors.Lime);
        bitmap.SetPixel(0, 1, SKColors.Blue);
        bitmap.SetPixel(1, 1, SKColors.White);

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
