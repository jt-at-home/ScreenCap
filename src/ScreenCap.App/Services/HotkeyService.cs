using Avalonia.Threading;
using ScreenCap.Core;
using ScreenCap.X11;

namespace ScreenCap.App.Services;

public sealed class HotkeyService : IDisposable
{
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan ReassertInterval = TimeSpan.FromSeconds(10);

    private readonly X11Hotkey _hotkey;
    private readonly DispatcherTimer _timer;
    private HotkeySpec? _current;
    private DateTime _lastPressedUtc;
    private DateTime _nextReassertUtc;
    private DateTime _nextRecoveryUtc;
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
            _nextReassertUtc = DateTime.UtcNow + ReassertInterval;
            _nextRecoveryUtc = DateTime.MinValue;
            _timer.Start();
            return true;
        }
        catch (X11Exception ex)
        {
            error = ex.Message;
            if (!_hotkey.IsGrabbed)
            {
                _current = null;
                _timer.Stop();
            }

            return false;
        }
    }

    public bool TryChange(string text, out string error)
    {
        var old = _current;
        if (old is not null &&
            _hotkey.IsGrabbed &&
            string.Equals(old.ToString(), text, StringComparison.OrdinalIgnoreCase))
        {
            error = string.Empty;
            return true;
        }

        return TryRegister(text, out error);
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

        var now = DateTime.UtcNow;
        X11HotkeyPollResult result;
        try
        {
            result = _hotkey.Poll();
        }
        catch (Exception)
        {
            TryRecover(now);
            return;
        }

        if ((result & X11HotkeyPollResult.KeyboardMappingChanged) != 0 ||
            now >= _nextReassertUtc)
        {
            TryRefresh(now);
        }

        if ((result & X11HotkeyPollResult.Pressed) == 0)
        {
            return;
        }

        if (now - _lastPressedUtc < TimeSpan.FromMilliseconds(750))
        {
            return;
        }

        _lastPressedUtc = now;
        Pressed?.Invoke();
    }

    private void TryRecover(DateTime now)
    {
        if (_current is null || now < _nextRecoveryUtc)
        {
            return;
        }

        _nextRecoveryUtc = now + RetryInterval;

        try
        {
            _hotkey.Register(_current.KeysymName, _current.X11Modifiers);
            _nextReassertUtc = now + ReassertInterval;
        }
        catch (Exception)
        {
            // Keep the timer running and try again on the next retry interval.
        }
    }

    private void TryRefresh(DateTime now)
    {
        try
        {
            _hotkey.Refresh();
            _nextReassertUtc = now + ReassertInterval;
        }
        catch (Exception)
        {
            _nextReassertUtc = now + RetryInterval;
        }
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
