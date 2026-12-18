using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia.Threading;

namespace ScreenCap.App.Services;

/// <summary>
/// Ensures that only one ScreenCap process runs per user. The first process
/// holds an exclusive lock and listens on a Unix domain socket; a later launch
/// asks that process to show its window and then exits.
/// </summary>
internal sealed class SingleInstanceGuard : IDisposable
{
    private const int LockExclusive = 2;
    private const int LockNonBlocking = 4;
    private const int Interrupted = 4;
    private const int WouldBlock = 11;

    private static SingleInstanceGuard? _current;

    private readonly FileStream? _lockFile;
    private Socket? _listener;
    private readonly string? _socketPath;
    private readonly CancellationTokenSource _cancellation = new();
    private readonly object _gate = new();
    private Action? _activationHandler;
    private bool _activationPending;
    private bool _disposed;

    private SingleInstanceGuard(FileStream? lockFile, Socket? listener, string? socketPath)
    {
        _lockFile = lockFile;
        _listener = listener;
        _socketPath = socketPath;
    }

    public static SingleInstanceGuard? Current => _current;

    /// <summary>
    /// Returns a guard for the first instance, or null when another instance is
    /// already running (it is asked to show itself before null is returned).
    /// </summary>
    public static SingleInstanceGuard? TryAcquire()
    {
        if (_current is not null)
        {
            return _current;
        }

        var directory = GetRuntimeDirectory();
        var identity = MakeFileSafe(Environment.UserName);
        var lockPath = Path.Combine(directory, $"screencap-{identity}.lock");
        var socketPath = Path.Combine(directory, $"screencap-{identity}.sock");

        FileStream lockFile;
        try
        {
            lockFile = new FileStream(
                lockPath,
                FileMode.OpenOrCreate,
                FileAccess.ReadWrite,
                FileShare.ReadWrite);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // On Unix, FileStream can report a sharing violation when another
            // ScreenCap already owns the lock file. Ask that process to come to
            // the front; if nothing answers, the runtime directory itself is
            // unusable (for example read-only), so keep running without the
            // guard rather than refusing to start.
            if (TrySignalExisting(socketPath))
            {
                return null;
            }

            Console.Error.WriteLine($"ScreenCap: single-instance lock unavailable: {ex.Message}");
            var fallback = new SingleInstanceGuard(null, null, null);
            _current = fallback;
            return fallback;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"ScreenCap: single-instance lock unavailable: {ex.Message}");
            var fallback = new SingleInstanceGuard(null, null, null);
            _current = fallback;
            return fallback;
        }

        var lockResult = TryLock(lockFile);
        if (lockResult == LockResult.Held)
        {
            lockFile.Dispose();
            TrySignalExisting(socketPath);
            return null;
        }

        if (lockResult == LockResult.Failed)
        {
            lockFile.Dispose();
            Console.Error.WriteLine("ScreenCap: single-instance lock could not be taken; continuing.");
            var fallback = new SingleInstanceGuard(null, null, null);
            _current = fallback;
            return fallback;
        }

        // A previous process may have exited without removing its socket.
        try
        {
            File.Delete(socketPath);
        }
        catch
        {
            // Ignore: binding will report the real problem.
        }

        Socket? listener = null;
        try
        {
            listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            listener.Bind(new UnixDomainSocketEndPoint(socketPath));
            listener.Listen(4);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"ScreenCap: single-instance listener unavailable: {ex.Message}");
            listener?.Dispose();
            listener = null;
        }

        var guard = new SingleInstanceGuard(lockFile, listener, listener is null ? null : socketPath);
        guard.StartListening();
        _current = guard;
        return guard;
    }

    private enum LockResult
    {
        Acquired,
        Held,
        Failed
    }

    private static LockResult TryLock(FileStream file)
    {
        var handle = file.SafeFileHandle;
        if (handle.IsInvalid)
        {
            return LockResult.Failed;
        }

        var descriptor = handle.DangerousGetHandle().ToInt32();
        while (true)
        {
            if (flock(descriptor, LockExclusive | LockNonBlocking) == 0)
            {
                return LockResult.Acquired;
            }

            var error = Marshal.GetLastPInvokeError();
            if (error == Interrupted)
            {
                continue;
            }

            return error == WouldBlock ? LockResult.Held : LockResult.Failed;
        }
    }

    [DllImport("libc", SetLastError = true)]
    private static extern int flock(int fd, int operation);

    /// <summary>
    /// Supplies the action that restores and focuses the main window. If a
    /// second instance connected before the window existed, the action runs now.
    /// </summary>
    public void SetActivationHandler(Action handler)
    {
        ArgumentNullException.ThrowIfNull(handler);

        bool invokeNow;
        lock (_gate)
        {
            _activationHandler = handler;
            invokeNow = _activationPending;
            _activationPending = false;
        }

        if (invokeNow)
        {
            handler();
        }
    }

    private static string GetRuntimeDirectory()
    {
        var runtimeDirectory = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        if (!string.IsNullOrWhiteSpace(runtimeDirectory))
        {
            try
            {
                Directory.CreateDirectory(runtimeDirectory);
                return runtimeDirectory;
            }
            catch
            {
                // Fall back to the temporary directory below.
            }
        }

        return Path.GetTempPath();
    }

    private static string MakeFileSafe(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            builder.Append(char.IsLetterOrDigit(character) || character is '-' or '_' or '.'
                ? character
                : '_');
        }

        return builder.Length == 0 ? "user" : builder.ToString();
    }

    private static bool TrySignalExisting(string socketPath)
    {
        // The first instance may still be starting up, so retry briefly before
        // giving up.
        for (var attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                using var client = new Socket(
                    AddressFamily.Unix,
                    SocketType.Stream,
                    ProtocolType.Unspecified);
                client.Connect(new UnixDomainSocketEndPoint(socketPath));

                using var stream = new NetworkStream(client, ownsSocket: false);
                var message = Encoding.UTF8.GetBytes("show\n");
                stream.Write(message, 0, message.Length);
                stream.Flush();
                return true;
            }
            catch (SocketException)
            {
                Thread.Sleep(100);
            }
            catch (Exception)
            {
                return false;
            }
        }

        return false;
    }

    private void StartListening()
    {
        if (_listener is null)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            while (!_cancellation.IsCancellationRequested)
            {
                Socket connection;
                try
                {
                    connection = await _listener.AcceptAsync(_cancellation.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (SocketException)
                {
                    break;
                }

                _ = Task.Run(() => HandleConnection(connection));
            }
        });
    }

    private void HandleConnection(Socket connection)
    {
        using (connection)
        {
            try
            {
                connection.ReceiveTimeout = 1000;
                using var stream = new NetworkStream(connection, ownsSocket: false);
                var buffer = new byte[16];
                var read = stream.Read(buffer, 0, buffer.Length);
                if (read >= 4 &&
                    buffer[0] == (byte)'s' &&
                    buffer[1] == (byte)'h' &&
                    buffer[2] == (byte)'o' &&
                    buffer[3] == (byte)'w')
                {
                    RequestActivation();
                }
            }
            catch (IOException)
            {
                // The other process went away before sending a request.
            }
            catch (ObjectDisposedException)
            {
                // The listener is shutting down.
            }
            catch (SocketException)
            {
                // The other process went away before sending a request.
            }
        }
    }

    private void RequestActivation()
    {
        Action? handler;
        lock (_gate)
        {
            handler = _activationHandler;
            if (handler is null)
            {
                _activationPending = true;
                return;
            }
        }

        Dispatcher.UIThread.Post(handler);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (ReferenceEquals(_current, this))
        {
            _current = null;
        }

        try
        {
            _cancellation.Cancel();
        }
        catch
        {
            // Best effort while shutting down.
        }

        try
        {
            _listener?.Dispose();
        }
        catch
        {
            // Best effort while shutting down.
        }

        _listener = null;

        if (_socketPath is not null)
        {
            try
            {
                File.Delete(_socketPath);
            }
            catch
            {
                // A stale socket file is harmless.
            }
        }

        _lockFile?.Dispose();
        _cancellation.Dispose();
    }
}
