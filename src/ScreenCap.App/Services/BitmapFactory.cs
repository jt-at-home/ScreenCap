using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using ScreenCap.Core;

namespace ScreenCap.App.Services;

public static class BitmapFactory
{
    public static WriteableBitmap Create(CaptureFrame frame)
    {
        var bitmap = new WriteableBitmap(
            new PixelSize(frame.Width, frame.Height),
            new Vector(96, 96),
            PixelFormat.Bgra8888,
            AlphaFormat.Opaque);

        using var locked = bitmap.Lock();
        for (var y = 0; y < frame.Height; y++)
        {
            var sourceOffset = y * frame.Stride;
            var destination = IntPtr.Add(locked.Address, y * locked.RowBytes);
            Marshal.Copy(frame.BgraPixels, sourceOffset, destination, frame.Width * 4);
        }

        return bitmap;
    }
}
