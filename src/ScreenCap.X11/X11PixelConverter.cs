using System.Buffers.Binary;
using System.Numerics;

namespace ScreenCap.X11;

public static class X11PixelConverter
{
    /// <summary>
    /// Converts an XImage ZPixmap buffer to tightly packed BGRA8888.
    /// </summary>
    public static byte[] ConvertToBgra(
        ReadOnlySpan<byte> source,
        int width,
        int height,
        int bytesPerLine,
        int bitsPerPixel,
        int byteOrder,
        ulong redMask,
        ulong greenMask,
        ulong blueMask)
    {
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
        if (bytesPerLine <= 0) throw new ArgumentOutOfRangeException(nameof(bytesPerLine));

        var bytesPerPixel = bitsPerPixel switch
        {
            16 => 2,
            24 => 3,
            32 => 4,
            _ => throw new X11Exception(
                X11ErrorCode.UnsupportedVisual,
                $"Unsupported X11 pixel format: {bitsPerPixel} bits per pixel.")
        };

        if (redMask == 0 || greenMask == 0 || blueMask == 0)
        {
            throw new X11Exception(
                X11ErrorCode.UnsupportedVisual,
                "The X11 visual has no usable TrueColor channel masks.");
        }

        var required = checked(bytesPerLine * height);
        if (source.Length < required)
        {
            throw new ArgumentException(
                $"Pixel buffer is too small ({source.Length} < {required}).",
                nameof(source));
        }

        var destination = GC.AllocateUninitializedArray<byte>(checked(width * height * 4));
        var msbFirst = byteOrder == X11Native.MsbFirst;

        for (var y = 0; y < height; y++)
        {
            var row = source.Slice(y * bytesPerLine, bytesPerLine);
            var outputOffset = y * width * 4;

            for (var x = 0; x < width; x++)
            {
                var pixel = ReadPixel(row, x * bytesPerPixel, bytesPerPixel, msbFirst);
                var offset = outputOffset + x * 4;

                destination[offset] = ExtractChannel(pixel, blueMask);
                destination[offset + 1] = ExtractChannel(pixel, greenMask);
                destination[offset + 2] = ExtractChannel(pixel, redMask);
                destination[offset + 3] = 255;
            }
        }

        return destination;
    }

    private static ulong ReadPixel(ReadOnlySpan<byte> row, int offset, int bytesPerPixel, bool msbFirst)
    {
        return bytesPerPixel switch
        {
            4 => msbFirst
                ? BinaryPrimitives.ReadUInt32BigEndian(row.Slice(offset, 4))
                : BinaryPrimitives.ReadUInt32LittleEndian(row.Slice(offset, 4)),
            3 => msbFirst
                ? ((ulong)row[offset] << 16) | ((ulong)row[offset + 1] << 8) | row[offset + 2]
                : ((ulong)row[offset + 2] << 16) | ((ulong)row[offset + 1] << 8) | row[offset],
            2 => msbFirst
                ? BinaryPrimitives.ReadUInt16BigEndian(row.Slice(offset, 2))
                : BinaryPrimitives.ReadUInt16LittleEndian(row.Slice(offset, 2)),
            _ => 0
        };
    }

    private static byte ExtractChannel(ulong pixel, ulong mask)
    {
        var shift = BitOperations.TrailingZeroCount(mask);
        var maximum = mask >> shift;
        if (maximum == 0)
        {
            return 0;
        }

        var value = (pixel & mask) >> shift;
        return (byte)((value * 255 + maximum / 2) / maximum);
    }
}
