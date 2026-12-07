using ScreenCap.Core;

namespace ScreenCap.Tests;

public sealed class CaptureFrameTests
{
    [Fact]
    public void Crop_copies_the_requested_region()
    {
        // 3x2 image, 4 bytes per pixel, one extra pixel of stride padding.
        var stride = 3 * 4 + 4;
        var pixels = new byte[stride * 2];
        for (var y = 0; y < 2; y++)
        {
            for (var x = 0; x < 3; x++)
            {
                var offset = y * stride + x * 4;
                pixels[offset] = (byte)(y * 10 + x);
                pixels[offset + 1] = 1;
                pixels[offset + 2] = 2;
                pixels[offset + 3] = 255;
            }
        }

        var frame = new CaptureFrame(3, 2, stride, 100, 200, pixels);
        var cropped = frame.Crop(new ScreenRect(101, 200, 2, 1));

        Assert.Equal(2, cropped.Width);
        Assert.Equal(1, cropped.Height);
        Assert.Equal(101, cropped.OriginX);
        Assert.Equal(200, cropped.OriginY);
        Assert.Equal(2 * 4, cropped.Stride);
        Assert.Equal(new byte[] { 1, 1, 2, 255, 2, 1, 2, 255 }, cropped.BgraPixels);
    }

    [Fact]
    public void Crop_rejects_a_region_outside_the_frame()
    {
        var frame = new CaptureFrame(1, 1, 4, 0, 0, new byte[4]);
        Assert.Throws<ArgumentOutOfRangeException>(() => frame.Crop(new ScreenRect(5, 5, 1, 1)));
    }
}
