using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace ScreenCap.App.Views;

public partial class CountdownWindow : Window
{
    private CancellationTokenSource? _cancellation;

    public CountdownWindow()
    {
        InitializeComponent();
    }

    public async Task<bool> RunAsync(
        int seconds,
        bool activateForKeyboard = true,
        CancellationToken cancellationToken = default)
    {
        if (seconds <= 0)
        {
            return true;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return false;
        }

        _cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        CancelButton.Content = activateForKeyboard ? "Cancel (Esc)" : "Cancel";
        Show();

        if (activateForKeyboard)
        {
            Activate();
            Focus();
        }

        try
        {
            for (var remaining = seconds; remaining > 0; remaining--)
            {
                NumberText.Text = remaining.ToString();
                await Task.Delay(TimeSpan.FromSeconds(1), _cancellation.Token);
            }

            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        finally
        {
            Hide();
            _cancellation.Dispose();
            _cancellation = null;
            Close();
        }
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e)
    {
        _cancellation?.Cancel();
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            _cancellation?.Cancel();
            e.Handled = true;
        }
    }
}
