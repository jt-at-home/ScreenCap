namespace ScreenCap.Core;

/// <summary>
/// A captured frame in tightly packed BGRA8888, top-down.
/// </summary>
public sealed class CaptureFrame
{
    public CaptureFrame(int width, int height, int stride, int originX, int originY, byte[] bgraPixels)
    {
        ArgumentNullException.ThrowIfNull(bgraPixels);

        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
        if (stride < width * 4) throw new ArgumentOutOfRangeException(nameof(stride));

        var required = checked(stride * height);
        if (bgraPixels.Length < required)
        {
            throw new ArgumentException($"Pixel buffer is too small ({bgraPixels.Length} < {required}).", nameof(bgraPixels));
        }

        Width = width;
        Height = height;
        Stride = stride;
        OriginX = originX;
        OriginY = originY;
        BgraPixels = bgraPixels;
    }

    public int Width { get; }

    public int Height { get; }

    public int Stride { get; }

    public int OriginX { get; }

    public int OriginY { get; }

    public byte[] BgraPixels { get; }

    public ScreenRect Bounds => new(OriginX, OriginY, Width, Height);

    /// <summary>
    /// Crops this frame using screen coordinates and returns a tightly packed frame.
    /// </summary>
    public CaptureFrame Crop(ScreenRect region)
    {
        var clipped = region.Intersect(Bounds);
        if (clipped.IsEmpty)
        {
            throw new ArgumentOutOfRangeException(nameof(region), "The crop rectangle does not overlap this frame.");
        }

        var destination = new byte[checked(clipped.Width * clipped.Height * 4)];
        var sourceX = clipped.X - OriginX;
        var sourceY = clipped.Y - OriginY;

        for (var row = 0; row < clipped.Height; row++)
        {
            var sourceOffset = checked((sourceY + row) * Stride + sourceX * 4);
            var destinationOffset = row * clipped.Width * 4;
            Buffer.BlockCopy(BgraPixels, sourceOffset, destination, destinationOffset, clipped.Width * 4);
        }

        return new CaptureFrame(clipped.Width, clipped.Height, clipped.Width * 4, clipped.X, clipped.Y, destination);
    }
}
