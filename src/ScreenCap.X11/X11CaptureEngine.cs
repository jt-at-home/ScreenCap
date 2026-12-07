using System.Runtime.InteropServices;
using ScreenCap.Core;

namespace ScreenCap.X11;

/// <summary>
/// Direct Xlib screen capture. Every public method opens its own display
/// connection, which keeps the type safe to call from a background thread.
/// </summary>
public sealed class X11CaptureEngine
{
    private static readonly IntPtr PointerRoot = new(1);

    public X11CaptureEngine()
    {
        X11Native.EnsureInitialized();
    }

    public ScreenRect GetScreenBounds()
    {
        var display = X11Native.OpenDisplay();
        try
        {
            var root = X11Native.XDefaultRootWindow(display);
            return GetScreenBounds(display, root);
        }
        finally
        {
            X11Native.XCloseDisplay(display);
        }
    }

    public CaptureFrame CaptureFullScreen()
    {
        var display = X11Native.OpenDisplay();
        try
        {
            var root = X11Native.XDefaultRootWindow(display);
            var screen = GetScreenBounds(display, root);
            return CaptureRegion(display, root, screen, screen);
        }
        finally
        {
            X11Native.XCloseDisplay(display);
        }
    }

    public CaptureFrame CaptureRegion(ScreenRect region)
    {
        if (region.IsEmpty)
        {
            throw new X11Exception(X11ErrorCode.InvalidRegion, "The requested capture region is empty.");
        }

        var display = X11Native.OpenDisplay();
        try
        {
            var root = X11Native.XDefaultRootWindow(display);
            var screen = GetScreenBounds(display, root);
            return CaptureRegion(display, root, screen, region);
        }
        finally
        {
            X11Native.XCloseDisplay(display);
        }
    }

    public ScreenRect GetActiveWindowBounds()
    {
        var display = X11Native.OpenDisplay();
        try
        {
            var root = X11Native.XDefaultRootWindow(display);
            var screen = GetScreenBounds(display, root);
            var window = GetActiveWindow(display, root);

            if (window == IntPtr.Zero || window == root)
            {
                throw new X11Exception(
                    X11ErrorCode.NoActiveWindow,
                    "No active window could be identified. Focus the window you want and try again.");
            }

            if (X11Native.XGetGeometry(
                    display,
                    window,
                    out _,
                    out _,
                    out _,
                    out var width,
                    out var height,
                    out _,
                    out _) == 0 ||
                width == 0 ||
                height == 0)
            {
                throw new X11Exception(
                    X11ErrorCode.NoActiveWindow,
                    "The active window has no usable geometry.");
            }

            if (X11Native.XTranslateCoordinates(
                    display,
                    window,
                    root,
                    0,
                    0,
                    out var x,
                    out var y,
                    out _) == 0)
            {
                throw new X11Exception(
                    X11ErrorCode.X11Failure,
                    "Could not translate the active window to screen coordinates.");
            }

            var frame = GetFrameExtents(display, window);
            var rect = new ScreenRect(
                x - frame.Left,
                y - frame.Top,
                checked((int)width + frame.Left + frame.Right),
                checked((int)height + frame.Top + frame.Bottom));

            var clipped = rect.Intersect(screen);
            if (clipped.IsEmpty)
            {
                throw new X11Exception(
                    X11ErrorCode.NoActiveWindow,
                    "The active window is outside the visible screen.");
            }

            return clipped;
        }
        finally
        {
            X11Native.XCloseDisplay(display);
        }
    }

    private static ScreenRect GetScreenBounds(IntPtr display, IntPtr root)
    {
        if (X11Native.XGetGeometry(
                display,
                root,
                out _,
                out _,
                out _,
                out var width,
                out var height,
                out _,
                out _) == 0 ||
            width == 0 ||
            height == 0)
        {
            throw new X11Exception(X11ErrorCode.X11Failure, "Could not read the X11 root window geometry.");
        }

        if (width > int.MaxValue || height > int.MaxValue)
        {
            throw new X11Exception(X11ErrorCode.X11Failure, "The X11 screen dimensions are out of range.");
        }

        return new ScreenRect(0, 0, (int)width, (int)height);
    }

    private static CaptureFrame CaptureRegion(IntPtr display, IntPtr root, ScreenRect screen, ScreenRect requested)
    {
        var clipped = requested.Intersect(screen);
        if (clipped.IsEmpty)
        {
            throw new X11Exception(
                X11ErrorCode.InvalidRegion,
                "The requested capture region does not overlap the screen.");
        }

        X11Native.ResetError();
        var imagePointer = X11Native.XGetImage(
            display,
            root,
            clipped.X,
            clipped.Y,
            (uint)clipped.Width,
            (uint)clipped.Height,
            X11Native.AllPlanes,
            X11Native.ZPixmap);

        X11Native.XSync(display, 0);

        if (imagePointer == IntPtr.Zero || X11Native.LastError != 0)
        {
            throw new X11Exception(
                X11ErrorCode.X11Failure,
                $"XGetImage failed (X error {X11Native.LastError}).",
                X11Native.LastError);
        }

        try
        {
            var image = Marshal.PtrToStructure<XImage>(imagePointer);
            if (image.Format != X11Native.ZPixmap)
            {
                throw new X11Exception(
                    X11ErrorCode.UnsupportedVisual,
                    $"Unsupported X11 image format {image.Format}; expected ZPixmap.");
            }

            if (image.Data == IntPtr.Zero || image.Width != clipped.Width || image.Height != clipped.Height)
            {
                throw new X11Exception(X11ErrorCode.X11Failure, "XGetImage returned an unexpected image.");
            }

            var sourceLength = checked(image.BytesPerLine * image.Height);
            ReadOnlySpan<byte> source;
            unsafe
            {
                source = new ReadOnlySpan<byte>(image.Data.ToPointer(), sourceLength);
            }

            var pixels = X11PixelConverter.ConvertToBgra(
                source,
                image.Width,
                image.Height,
                image.BytesPerLine,
                image.BitsPerPixel,
                image.ByteOrder,
                image.RedMask,
                image.GreenMask,
                image.BlueMask);

            return new CaptureFrame(
                image.Width,
                image.Height,
                image.Width * 4,
                clipped.X,
                clipped.Y,
                pixels);
        }
        finally
        {
            X11Native.XDestroyImage(imagePointer);
        }
    }

    private static IntPtr GetActiveWindow(IntPtr display, IntPtr root)
    {
        var property = X11Native.XInternAtom(display, "_NET_ACTIVE_WINDOW", onlyIfExists: 0);
        if (property != IntPtr.Zero)
        {
            var values = ReadPropertyLongs(display, root, property, 1);
            if (values is { Length: > 0 } && values[0] != 0)
            {
                return GetToplevel(display, root, new IntPtr(values[0]));
            }
        }

        X11Native.XGetInputFocus(display, out var focus, out _);
        if (focus == IntPtr.Zero || focus == PointerRoot)
        {
            throw new X11Exception(
                X11ErrorCode.NoActiveWindow,
                "No active window could be identified. Focus the window you want and try again.");
        }

        return GetToplevel(display, root, focus);
    }

    private static IntPtr GetToplevel(IntPtr display, IntPtr root, IntPtr window)
    {
        var current = window;
        for (var depth = 0; depth < 64; depth++)
        {
            if (current == IntPtr.Zero || current == root)
            {
                return current;
            }

            if (X11Native.XQueryTree(display, current, out _, out var parent, out var children, out _) == 0)
            {
                return current;
            }

            if (children != IntPtr.Zero)
            {
                X11Native.XFree(children);
            }

            if (parent == IntPtr.Zero || parent == root)
            {
                return current;
            }

            current = parent;
        }

        return current;
    }

    private static (int Left, int Right, int Top, int Bottom) GetFrameExtents(IntPtr display, IntPtr window)
    {
        var property = X11Native.XInternAtom(display, "_NET_FRAME_EXTENTS", onlyIfExists: 1);
        if (property == IntPtr.Zero)
        {
            return (0, 0, 0, 0);
        }

        var values = ReadPropertyLongs(display, window, property, 4);
        if (values is not { Length: >= 4 })
        {
            return (0, 0, 0, 0);
        }

        return (
            ClampExtent(values[0]),
            ClampExtent(values[1]),
            ClampExtent(values[2]),
            ClampExtent(values[3]));
    }

    private static int ClampExtent(long value) => (int)Math.Clamp(value, 0, 4096);

    private static long[]? ReadPropertyLongs(IntPtr display, IntPtr window, IntPtr property, long count)
    {
        var status = X11Native.XGetWindowProperty(
            display,
            window,
            property,
            0,
            count,
            0,
            IntPtr.Zero,
            out _,
            out var format,
            out var itemCount,
            out _,
            out var data);

        if (status != X11Native.Success || data == IntPtr.Zero || format != 32 || itemCount == 0)
        {
            if (data != IntPtr.Zero)
            {
                X11Native.XFree(data);
            }

            return null;
        }

        try
        {
            var values = new long[itemCount];
            var wordSize = IntPtr.Size;
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = wordSize == 8
                    ? Marshal.ReadInt64(data, i * 8)
                    : Marshal.ReadInt32(data, i * 4);
            }

            return values;
        }
        finally
        {
            X11Native.XFree(data);
        }
    }
}
