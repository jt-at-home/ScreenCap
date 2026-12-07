using ScreenCap.X11;

namespace ScreenCap.Tests;

public sealed class X11PixelConverterTests
{
    [Fact]
    public void Converts_32_bit_red_and_green_to_bgra()
    {
        // X11 TrueColor 32bpp, LSB first: 0x00RRGGBB.
        var source = new byte[]
        {
            0x00, 0x00, 0xFF, 0x00, // red
            0x00, 0xFF, 0x00, 0x00  // green
        };

        var result = X11PixelConverter.ConvertToBgra(
            source, 2, 1, 8, 32, X11NativeConstants.LsbFirst,
            0x00FF0000, 0x0000FF00, 0x000000FF);

        Assert.Equal(new byte[] { 0, 0, 255, 255, 0, 255, 0, 255 }, result);
    }

    [Fact]
    public void Converts_16_bit_rgb565()
    {
        // 0xF800 = red; 0x07E0 = green; little-endian.
        var source = new byte[] { 0x00, 0xF8, 0xE0, 0x07 };

        var result = X11PixelConverter.ConvertToBgra(
            source, 2, 1, 4, 16, X11NativeConstants.LsbFirst,
            0xF800, 0x07E0, 0x001F);

        Assert.Equal(255, result[2]);
        Assert.Equal(255, result[5]);
        Assert.Equal(255, result[7]);
    }

    [Fact]
    public void Converts_24_bit_packed()
    {
        // 24bpp little-endian BGR bytes for red.
        var source = new byte[] { 0x00, 0x00, 0xFF };

        var result = X11PixelConverter.ConvertToBgra(
            source, 1, 1, 3, 24, X11NativeConstants.LsbFirst,
            0xFF0000, 0x00FF00, 0x0000FF);

        Assert.Equal(new byte[] { 0, 0, 255, 255 }, result);
    }

    [Fact]
    public void Rejects_unsupported_bits_per_pixel()
    {
        var exception = Assert.Throws<X11Exception>(() =>
            X11PixelConverter.ConvertToBgra(
                new byte[8], 1, 1, 8, 8, X11NativeConstants.LsbFirst,
                0xFF0000, 0x00FF00, 0x0000FF));

        Assert.Equal(X11ErrorCode.UnsupportedVisual, exception.Code);
    }

    [Fact]
    public void Rejects_short_source_buffer()
    {
        Assert.Throws<ArgumentException>(() =>
            X11PixelConverter.ConvertToBgra(
                new byte[3], 2, 1, 8, 32, X11NativeConstants.LsbFirst,
                0xFF0000, 0x00FF00, 0x0000FF));
    }
}

internal static class X11NativeConstants
{
    public const int LsbFirst = 0;
}
