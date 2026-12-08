using System.Runtime.InteropServices;
using ScreenCap.Core;
using SkiaSharp;

namespace ScreenCap.Portal;

/// <summary>
/// Decodes the image file the portal hands back and converts it to the
/// tightly packed BGRA format used throughout ScreenCap.
/// </summary>
internal static class PortalImageDecoder
{
    private const long MaxPixels = 200_000_000;

    public static CaptureFrame Decode(byte[] data)
    {
        if (data is not { Length: > 0 })
        {
            throw new PortalException(
                PortalErrorCode.InvalidResponse,
                "The desktop portal returned an empty screenshot.");
        }

        SKCodec? codec;
        try
        {
            codec = SKCodec.Create(new MemoryStream(data, writable: false));
        }
        catch (Exception ex)
        {
            throw new PortalException(
                PortalErrorCode.InvalidResponse,
                "The portal screenshot could not be decoded: " + ex.Message,
                ex);
        }

        using (codec)
        {
            if (codec is null)
            {
                throw new PortalException(
                    PortalErrorCode.InvalidResponse,
                    "The portal returned a file that is not a supported image.");
            }

            var source = codec.Info;
            if (source.Width <= 0 || source.Height <= 0)
            {
                throw new PortalException(
                    PortalErrorCode.InvalidResponse,
                    "The portal screenshot has invalid dimensions.");
            }

            if ((long)source.Width * source.Height > MaxPixels)
            {
                throw new PortalException(
                    PortalErrorCode.InvalidResponse,
                    $"The portal screenshot is too large ({source.Width} x {source.Height}).");
            }

            // ScreenCap treats captures as opaque. Decode to unpremultiplied
            // BGRA (the usual screenshot files are opaque anyway) and force the
            // alpha channel opaque afterwards.
            var alphaType = source.AlphaType == SKAlphaType.Opaque
                ? SKAlphaType.Opaque
                : SKAlphaType.Unpremul;
            var info = new SKImageInfo(source.Width, source.Height, SKColorType.Bgra8888, alphaType);
            using var bitmap = new SKBitmap(info);
            if (bitmap.GetPixels() == IntPtr.Zero)
            {
                throw new PortalException(
                    PortalErrorCode.InvalidResponse,
                    "The portal screenshot could not be allocated.");
            }

            var result = codec.GetPixels(info, bitmap.GetPixels());
            if (result != SKCodecResult.Success)
            {
                throw new PortalException(
                    PortalErrorCode.InvalidResponse,
                    $"The portal screenshot could not be decoded ({result}).");
            }

            var stride = source.Width * 4;
            var pixels = new byte[checked(stride * source.Height)];
            var rowBytes = bitmap.RowBytes;
            if (rowBytes == stride)
            {
                Marshal.Copy(bitmap.GetPixels(), pixels, 0, pixels.Length);
            }
            else
            {
                for (var y = 0; y < source.Height; y++)
                {
                    Marshal.Copy(
                        IntPtr.Add(bitmap.GetPixels(), y * rowBytes),
                        pixels,
                        y * stride,
                        stride);
                }
            }

            if (alphaType != SKAlphaType.Opaque)
            {
                for (var i = 3; i < pixels.Length; i += 4)
                {
                    pixels[i] = 255;
                }
            }

            return new CaptureFrame(source.Width, source.Height, stride, 0, 0, pixels);
        }
    }
}
