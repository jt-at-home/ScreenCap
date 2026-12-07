using System.Runtime.InteropServices;

namespace ScreenCap.X11;

/// <summary>
/// A global X11 key grab. The caller must poll <see cref="TryPoll"/> from the
/// same thread that registered it.
/// </summary>
public sealed class X11Hotkey : IDisposable
{
    private const int XEventSize = 192;

    private readonly IntPtr _display;
    private readonly IntPtr _root;
    private readonly List<uint> _grabbedModifiers = new();
    private int _keyCode;
    private bool _disposed;

    public X11Hotkey()
    {
        X11Native.EnsureInitialized();
        _display = X11Native.OpenDisplay();
        _root = X11Native.XDefaultRootWindow(_display);
    }

    public void Register(string keysymName, uint modifiers)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(keysymName);

        Unregister();
        DrainEvents();

        var keysym = X11Native.XStringToKeysym(keysymName);
        if (keysym == IntPtr.Zero)
        {
            throw new X11Exception(
                X11ErrorCode.HotkeyConflict,
                $"X11 does not know the key '{keysymName}'.");
        }

        var keycode = X11Native.XKeysymToKeycode(_display, keysym);
        if (keycode == 0)
        {
            throw new X11Exception(
                X11ErrorCode.HotkeyConflict,
                $"The key '{keysymName}' is not present on the current keyboard layout.");
        }

        var combinations = new[]
        {
            modifiers,
            modifiers | X11Native.LockMask,
            modifiers | X11Native.Mod2Mask,
            modifiers | X11Native.LockMask | X11Native.Mod2Mask
        }.Distinct().ToArray();

        X11Native.ResetError();
        var grabbed = new List<uint>();
        foreach (var combination in combinations)
        {
            X11Native.XGrabKey(
                _display,
                keycode,
                combination,
                _root,
                ownerEvents: 1,
                pointerMode: X11Native.GrabModeAsync,
                keyboardMode: X11Native.GrabModeAsync);
            grabbed.Add(combination);
        }

        X11Native.XSync(_display, 0);
        var error = X11Native.LastError;
        if (error != 0)
        {
            foreach (var combination in grabbed)
            {
                X11Native.XUngrabKey(_display, keycode, combination, _root);
            }

            X11Native.XSync(_display, 0);

            if (error == X11Native.BadAccess)
            {
                throw new X11Exception(
                    X11ErrorCode.HotkeyConflict,
                    "That hotkey is already grabbed by another application. Choose a different combination.");
            }

            throw new X11Exception(
                X11ErrorCode.X11Failure,
                $"Could not grab the hotkey (X error {error}).",
                error);
        }

        _keyCode = keycode;
        _grabbedModifiers.Clear();
        _grabbedModifiers.AddRange(grabbed);
    }

    public bool TryPoll()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        unsafe
        {
            byte* buffer = stackalloc byte[XEventSize];
            while (X11Native.XPending(_display) > 0)
            {
                X11Native.XNextEvent(_display, (IntPtr)buffer);
                var keyEvent = Marshal.PtrToStructure<XKeyEvent>((IntPtr)buffer);
                if (keyEvent.Type == X11Native.KeyPress && keyEvent.Keycode == _keyCode)
                {
                    return true;
                }
            }
        }

        return false;
    }

    public void Unregister()
    {
        if (_display == IntPtr.Zero || _keyCode == 0 || _grabbedModifiers.Count == 0)
        {
            _keyCode = 0;
            _grabbedModifiers.Clear();
            return;
        }

        foreach (var modifiers in _grabbedModifiers)
        {
            X11Native.XUngrabKey(_display, _keyCode, modifiers, _root);
        }

        X11Native.XSync(_display, 0);
        _keyCode = 0;
        _grabbedModifiers.Clear();
    }

    private void DrainEvents()
    {
        unsafe
        {
            byte* buffer = stackalloc byte[XEventSize];
            while (X11Native.XPending(_display) > 0)
            {
                X11Native.XNextEvent(_display, (IntPtr)buffer);
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Unregister();
        X11Native.XCloseDisplay(_display);
    }
}
