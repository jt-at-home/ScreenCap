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
    private readonly X11Hotkey _hotkey;
    private readonly DispatcherTimer _timer;
    private HotkeySpec? _current;
    private DateTime _lastPressedUtc;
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
            _timer.Start();
            return Task.FromResult(HotkeyRegistrationResult.Ok());
        }
        catch (X11Exception ex)
        {
            _current = null;
            _timer.Stop();
            return Task.FromResult(HotkeyRegistrationResult.Failed(ex.Message));
        }
    }

    public async Task<HotkeyRegistrationResult> ChangeAsync(
        string text,
        CancellationToken cancellationToken = default)
    {
        var old = _current;
        if (old is not null && string.Equals(old.ToString(), text, StringComparison.OrdinalIgnoreCase))
        {
            return HotkeyRegistrationResult.Ok();
        }

        var result = await RegisterAsync(text, cancellationToken);
        if (result.Success)
        {
            return result;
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
                return HotkeyRegistrationResult.Failed(
                    result.Error + " The previous hotkey could not be restored: " + restoreError.Message);
            }
        }

        return result;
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
