using System.Runtime.InteropServices;

namespace ScreenCap.X11;

internal static class X11Native
{
    public const string Library = "libX11.so.6";

    public const int ZPixmap = 2;
    public const int LsbFirst = 0;
    public const int MsbFirst = 1;
    public const int KeyPress = 2;
    public const int MappingNotify = 34;
    public const int GrabModeAsync = 1;
    public const int AnyPropertyType = 0;
    public const int Success = 0;
    public const int BadAccess = 10;
    public const int LockMask = 2;
    public const int Mod2Mask = 16;
    public const ulong AllPlanes = ulong.MaxValue;

    private static readonly object InitLock = new();
    private static bool _initialized;
    private static IntPtr _previousErrorHandler;

    // Xlib invokes the handler on the thread that made the failing request.
    [ThreadStatic]
    private static int _lastError;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int XErrorHandler(IntPtr display, IntPtr errorEvent);

    private static readonly XErrorHandler ErrorHandler = OnXError;

    public static int LastError => _lastError;

    public static void ResetError() => _lastError = 0;

    public static void EnsureInitialized()
    {
        lock (InitLock)
        {
            if (_initialized)
            {
                return;
            }

            try
            {
                if (XInitThreads() == 0)
                {
                    throw new X11Exception(X11ErrorCode.NotInitialized, "Xlib thread initialization failed.");
                }

                _previousErrorHandler = XSetErrorHandler(ErrorHandler);
                _initialized = true;
            }
            catch (DllNotFoundException ex)
            {
                throw new X11Exception(
                    X11ErrorCode.NoDisplay,
                    "libX11.so.6 was not found. Install the libx11-6 package.",
                    inner: ex);
            }
            catch (EntryPointNotFoundException ex)
            {
                throw new X11Exception(
                    X11ErrorCode.NotInitialized,
                    "The installed libX11 does not expose the required entry points.",
                    inner: ex);
            }
        }
    }

    public static IntPtr OpenDisplay()
    {
        EnsureInitialized();
        var display = XOpenDisplay(null);
        if (display == IntPtr.Zero)
        {
            throw new X11Exception(
                X11ErrorCode.NoDisplay,
                "Could not open the X11 display. ScreenCap requires an X11 session (Wayland is not supported yet).");
        }

        return display;
    }

    private static int OnXError(IntPtr display, IntPtr errorEvent)
    {
        _lastError = Marshal.ReadInt32(errorEvent, 0);
        return 0;
    }

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern int XInitThreads();

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr XOpenDisplay([MarshalAs(UnmanagedType.LPUTF8Str)] string? displayName);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern int XCloseDisplay(IntPtr display);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern int XDefaultScreen(IntPtr display);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr XDefaultRootWindow(IntPtr display);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern int XGetGeometry(
        IntPtr display,
        IntPtr drawable,
        out IntPtr root,
        out int x,
        out int y,
        out uint width,
        out uint height,
        out uint borderWidth,
        out uint depth);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr XGetImage(
        IntPtr display,
        IntPtr drawable,
        int x,
        int y,
        uint width,
        uint height,
        ulong planeMask,
        int format);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern int XDestroyImage(IntPtr image);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    internal static extern IntPtr XSetErrorHandler(XErrorHandler handler);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr XInternAtom(
        IntPtr display,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string atomName,
        int onlyIfExists);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern int XGetWindowProperty(
        IntPtr display,
        IntPtr window,
        IntPtr property,
        long longOffset,
        long longLength,
        int delete,
        IntPtr requiredType,
        out IntPtr actualType,
        out int actualFormat,
        out ulong nitems,
        out ulong bytesAfter,
        out IntPtr propertyData);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern int XFree(IntPtr data);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern int XGetInputFocus(IntPtr display, out IntPtr focus, out int revertTo);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern int XQueryTree(
        IntPtr display,
        IntPtr window,
        out IntPtr root,
        out IntPtr parent,
        out IntPtr children,
        out uint childCount);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern int XTranslateCoordinates(
        IntPtr display,
        IntPtr sourceWindow,
        IntPtr destinationWindow,
        int sourceX,
        int sourceY,
        out int destinationX,
        out int destinationY,
        out IntPtr child);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern int XGrabKey(
        IntPtr display,
        int keyCode,
        uint modifiers,
        IntPtr grabWindow,
        int ownerEvents,
        int pointerMode,
        int keyboardMode);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern int XUngrabKey(
        IntPtr display,
        int keyCode,
        uint modifiers,
        IntPtr grabWindow);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr XStringToKeysym([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern byte XKeysymToKeycode(IntPtr display, IntPtr keysym);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern int XRefreshKeyboardMapping(IntPtr mappingEvent);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern int XSync(IntPtr display, int discard);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern int XPending(IntPtr display);

    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
    public static extern int XNextEvent(IntPtr display, IntPtr eventReturn);
}

[StructLayout(LayoutKind.Sequential)]
internal struct XImage
{
    public int Width;
    public int Height;
    public int XOffset;
    public int Format;
    public IntPtr Data;
    public int ByteOrder;
    public int BitmapUnit;
    public int BitmapBitOrder;
    public int BitmapPad;
    public int Depth;
    public int BytesPerLine;
    public int BitsPerPixel;
    public nuint RedMask;
    public nuint GreenMask;
    public nuint BlueMask;
}

[StructLayout(LayoutKind.Sequential)]
internal struct XKeyEvent
{
    public int Type;
    public ulong Serial;
    public int SendEvent;
    public IntPtr Display;
    public IntPtr Window;
    public IntPtr Root;
    public IntPtr Subwindow;
    public ulong Time;
    public int X;
    public int Y;
    public int XRoot;
    public int YRoot;
    public uint State;
    public uint Keycode;
    public int SameScreen;
}
