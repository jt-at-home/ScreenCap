using Avalonia.Threading;
using ScreenCap.Core;
using ScreenCap.X11;

namespace ScreenCap.App.Services;

/// <summary>
/// Global X11 hotkey. Polls the grab on the UI dispatcher thread, which is also
/// where <see cref="Pressed"/> is raised.
/// </summary>
public sealed class X11HotkeyService : IHotkeyService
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

    public X11HotkeyService()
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

    public Task<HotkeyRegistrationResult> RegisterAsync(
        string text,
        CancellationToken cancellationToken = default)
    {
        if (!HotkeySpec.TryParse(text, out var spec, out var error))
        {
            return Task.FromResult(HotkeyRegistrationResult.Failed(error));
        }

        try
        {
            _hotkey.Register(spec!.KeysymName, spec.X11Modifiers);
            _current = spec;
            _lastPressedUtc = DateTime.MinValue;
            _nextReassertUtc = DateTime.UtcNow + ReassertInterval;
            _nextRecoveryUtc = DateTime.MinValue;
            _timer.Start();
            return Task.FromResult(HotkeyRegistrationResult.Ok());
        }
        catch (X11Exception ex)
        {
            if (!_hotkey.IsGrabbed)
            {
                _current = null;
                _timer.Stop();
            }

            return Task.FromResult(HotkeyRegistrationResult.Failed(ex.Message));
        }
    }

    public async Task<HotkeyRegistrationResult> ChangeAsync(
        string text,
        CancellationToken cancellationToken = default)
    {
        var old = _current;
        if (old is not null &&
            _hotkey.IsGrabbed &&
            string.Equals(old.ToString(), text, StringComparison.OrdinalIgnoreCase))
        {
            return HotkeyRegistrationResult.Ok();
        }

        return await RegisterAsync(text, cancellationToken);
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
