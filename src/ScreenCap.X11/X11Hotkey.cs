using System.Runtime.InteropServices;

namespace ScreenCap.X11;

[Flags]
public enum X11HotkeyPollResult
{
    None = 0,
    Pressed = 1,
    KeyboardMappingChanged = 2
}

/// <summary>
/// A global X11 key grab. The caller must poll <see cref="Poll"/> from the
/// same thread that registered it.
/// </summary>
public sealed class X11Hotkey : IDisposable
{
    private const int XEventSize = 192;

    private readonly IntPtr _display;
    private readonly IntPtr _root;
    private readonly List<uint> _grabbedModifiers = new();
    private string? _keysymName;
    private uint _modifiers;
    private int _keyCode;
    private bool _disposed;

    public X11Hotkey()
    {
        X11Native.EnsureInitialized();
        _display = X11Native.OpenDisplay();
        _root = X11Native.XDefaultRootWindow(_display);
    }

    public bool IsGrabbed => _keyCode != 0;

    public void Register(string keysymName, uint modifiers)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(keysymName);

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

        var changed = _keyCode != keycode || !_grabbedModifiers.SequenceEqual(grabbed);
        ReleaseSupersededGrab(keycode, grabbed);

        _keyCode = keycode;
        _grabbedModifiers.Clear();
        _grabbedModifiers.AddRange(grabbed);
        _keysymName = keysymName;
        _modifiers = modifiers;

        if (changed)
        {
            DrainEvents();
        }
    }

    /// <summary>
    /// Re-resolves the configured key and re-grabs it. This repairs grabs after
    /// keyboard layout or mapping changes and reasserts a grab that was dropped.
    /// </summary>
    public void Refresh()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_keysymName is null)
        {
            throw new X11Exception(
                X11ErrorCode.NotInitialized,
                "No hotkey is registered.");
        }

        Register(_keysymName, _modifiers);
    }

    public X11HotkeyPollResult Poll()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var result = X11HotkeyPollResult.None;

        unsafe
        {
            byte* buffer = stackalloc byte[XEventSize];
            while (X11Native.XPending(_display) > 0)
            {
                var eventPtr = (IntPtr)buffer;
                X11Native.XNextEvent(_display, eventPtr);
                var type = Marshal.ReadInt32(eventPtr);
                if (type == X11Native.MappingNotify)
                {
                    X11Native.XRefreshKeyboardMapping(eventPtr);
                    result |= X11HotkeyPollResult.KeyboardMappingChanged;
                }
                else if (type == X11Native.KeyPress)
                {
                    var keyEvent = Marshal.PtrToStructure<XKeyEvent>(eventPtr);
                    if (keyEvent.Keycode == _keyCode)
                    {
                        result |= X11HotkeyPollResult.Pressed;
                    }
                }
            }
        }

        return result;
    }

    public bool TryPoll() =>
        (Poll() & X11HotkeyPollResult.Pressed) != 0;

    public void Unregister()
    {
        if (_display != IntPtr.Zero && _keyCode != 0)
        {
            ReleaseSupersededGrab(keycode: 0, keep: null);
        }

        _keyCode = 0;
        _grabbedModifiers.Clear();
        _keysymName = null;
        _modifiers = 0;
    }

    private void ReleaseSupersededGrab(int keycode, List<uint>? keep)
    {
        if (_keyCode == 0 || _grabbedModifiers.Count == 0)
        {
            return;
        }

        var released = false;
        foreach (var modifiers in _grabbedModifiers)
        {
            if (_keyCode == keycode && keep is not null && keep.Contains(modifiers))
            {
                continue;
            }

            X11Native.XUngrabKey(_display, _keyCode, modifiers, _root);
            released = true;
        }

        if (released)
        {
            X11Native.XSync(_display, 0);
        }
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
