namespace ScreenCap.Core;

/// <summary>
/// Converts pointer positions in an overlay's device-independent coordinates
/// into a normalized image-pixel rectangle.
/// </summary>
public static class SelectionGeometry
{
    public const int DefaultMinimumSize = 3;

    public static ScreenRect Normalize(
        double startX,
        double startY,
        double endX,
        double endY,
        double viewWidth,
        double viewHeight,
        int imageWidth,
        int imageHeight,
        int minimumSize = DefaultMinimumSize)
    {
        if (viewWidth <= 0 || viewHeight <= 0 || imageWidth <= 0 || imageHeight <= 0)
        {
            return default;
        }

        var scaleX = imageWidth / viewWidth;
        var scaleY = imageHeight / viewHeight;

        var aX = Math.Clamp(startX * scaleX, 0, imageWidth);
        var aY = Math.Clamp(startY * scaleY, 0, imageHeight);
        var bX = Math.Clamp(endX * scaleX, 0, imageWidth);
        var bY = Math.Clamp(endY * scaleY, 0, imageHeight);

        var left = (int)Math.Round(Math.Min(aX, bX), MidpointRounding.AwayFromZero);
        var top = (int)Math.Round(Math.Min(aY, bY), MidpointRounding.AwayFromZero);
        var right = (int)Math.Round(Math.Max(aX, bX), MidpointRounding.AwayFromZero);
        var bottom = (int)Math.Round(Math.Max(aY, bY), MidpointRounding.AwayFromZero);

        left = Math.Clamp(left, 0, imageWidth);
        top = Math.Clamp(top, 0, imageHeight);
        right = Math.Clamp(right, 0, imageWidth);
        bottom = Math.Clamp(bottom, 0, imageHeight);

        var width = right - left;
        var height = bottom - top;

        if (width < minimumSize || height < minimumSize)
        {
            return default;
        }

        return new ScreenRect(left, top, width, height);
    }
}
