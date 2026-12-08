using ScreenCap.Portal;

namespace ScreenCap.Tests;

public sealed class PortalImageDecoderTests
{
    [Fact]
    public void Decodes_a_png_to_bgra_pixels()
    {
        var png = TestImages.Create2x2Png();

        var frame = PortalImageDecoder.Decode(png);

        Assert.Equal(2, frame.Width);
        Assert.Equal(2, frame.Height);
        Assert.Equal(8, frame.Stride);
        Assert.Equal(16, frame.BgraPixels.Length);

        AssertPixel(frame, 0, 0, 0, 0, 255);    // red
        AssertPixel(frame, 1, 0, 0, 255, 0);    // green
        AssertPixel(frame, 0, 1, 255, 0, 0);    // blue
        AssertPixel(frame, 1, 1, 255, 255, 255); // white
    }

    [Fact]
    public void Rejects_data_that_is_not_an_image()
    {
        var exception = Assert.Throws<PortalException>(
            () => PortalImageDecoder.Decode(new byte[] { 1, 2, 3, 4 }));

        Assert.Equal(PortalErrorCode.InvalidResponse, exception.Code);
    }

    [Fact]
    public void Rejects_an_empty_file()
    {
        var exception = Assert.Throws<PortalException>(() => PortalImageDecoder.Decode(Array.Empty<byte>()));

        Assert.Equal(PortalErrorCode.InvalidResponse, exception.Code);
    }

    private static void AssertPixel(
        ScreenCap.Core.CaptureFrame frame,
        int x,
        int y,
        byte blue,
        byte green,
        byte red)
    {
        var offset = y * frame.Stride + x * 4;
        Assert.Equal(blue, frame.BgraPixels[offset]);
        Assert.Equal(green, frame.BgraPixels[offset + 1]);
        Assert.Equal(red, frame.BgraPixels[offset + 2]);
        Assert.Equal(255, frame.BgraPixels[offset + 3]);
    }
}
