using Avalonia.Threading;
using ScreenCap.Core;
using ScreenCap.X11;

namespace ScreenCap.App.Services;

public sealed class HotkeyService : IDisposable
{
    private readonly X11Hotkey _hotkey;
    private readonly DispatcherTimer _timer;
    private HotkeySpec? _current;
    private DateTime _lastPressedUtc;
    private bool _disposed;

    public HotkeyService()
    {
        _hotkey = new X11Hotkey();
        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(50)
        };
        _timer.Tick += OnTimerTick;
    }

    public event Action? Pressed;

    public HotkeySpec? Current => _current;

    public bool TryRegister(string text, out string error)
    {
        error = string.Empty;

        if (!HotkeySpec.TryParse(text, out var spec, out var parseError))
        {
            error = parseError;
            return false;
        }

        try
        {
            _hotkey.Register(spec!.KeysymName, spec.X11Modifiers);
            _current = spec;
            _lastPressedUtc = DateTime.MinValue;
            _timer.Start();
            return true;
        }
        catch (X11Exception ex)
        {
            error = ex.Message;
            _current = null;
            _timer.Stop();
            return false;
        }
    }

    public bool TryChange(string text, out string error)
    {
        var old = _current;
        if (old is not null && string.Equals(old.ToString(), text, StringComparison.OrdinalIgnoreCase))
        {
            error = string.Empty;
            return true;
        }

        if (TryRegister(text, out error))
        {
            return true;
        }

        if (old is not null)
        {
            try
            {
                _hotkey.Register(old.KeysymName, old.X11Modifiers);
                _current = old;
                _timer.Start();
            }
            catch (X11Exception restoreError)
            {
                _timer.Stop();
                _current = null;
                error += " The previous hotkey could not be restored: " + restoreError.Message;
            }
        }

        return false;
    }

    public void Stop()
    {
        _timer.Stop();
        _hotkey.Unregister();
        _current = null;
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        if (_current is null)
        {
            return;
        }

        bool pressed;
        try
        {
            pressed = _hotkey.TryPoll();
        }
        catch
        {
            Stop();
            return;
        }

        if (!pressed)
        {
            return;
        }

        var now = DateTime.UtcNow;
        if (now - _lastPressedUtc < TimeSpan.FromMilliseconds(750))
        {
            return;
        }

        _lastPressedUtc = now;
        Pressed?.Invoke();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _timer.Tick -= OnTimerTick;
        _timer.Stop();
        _hotkey.Dispose();
    }
}
