using System.IO.Pipes;

namespace Boom.Launcher;

internal sealed class MenuPipe : IDisposable
{
    internal enum Notice : byte { Cancel, Title, Parked, Activate, Ready }
    private const int SINGLE_CLIENT = 1, NOTICE_BYTES = 1, SIGNAL_INDEX = 0, CONNECT_MS = 5000;
    private const string LOCAL = ".", MAC_SOCKET_PREFIX = "/tmp/CoreFxPipe_";
    internal static bool UseForLauncher => OperatingSystem.IsLinux() || OperatingSystem.IsMacOS();
    private static readonly PipeOptions OPTIONS = BitHelper.Combine(PipeOptions.Asynchronous, PipeOptions.CurrentUserOnly);
    private readonly PipeStream _pipe;
    private readonly Task _connection;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _reader;
    private readonly object _writeLock = new();
    private bool _cancelPending;

    private MenuPipe(PipeStream pipe, Action<Notice> receive)
    {
        _pipe = pipe;
        _connection = pipe is NamedPipeServerStream server
            ? server.WaitForConnectionAsync(_stop.Token) : Task.CompletedTask;
        _reader = _Read(receive);
    }

    private static string _PipeName(string name)
    {
        if (!OperatingSystem.IsMacOS()) return name;

        if (string.IsNullOrWhiteSpace(name) || Path.GetFileName(name) != name) throw new ArgumentException(nameof(name));

        return MAC_SOCKET_PREFIX + name;
    }

    public static MenuPipe Listen(string name, Action<Notice> receive) =>
        new(new NamedPipeServerStream(_PipeName(name), PipeDirection.InOut, SINGLE_CLIENT, PipeTransmissionMode.Byte, OPTIONS), receive);

    public static MenuPipe Connect(string name, Action<Notice> receive)
    {
        var client = new NamedPipeClientStream(LOCAL, _PipeName(name), PipeDirection.InOut, OPTIONS);
        try
        {
            client.Connect(CONNECT_MS);
            return new(client, receive);
        }
        catch { client.Dispose(); throw; }
    }

    private async Task _Read(Action<Notice> receive)
    {
        var buffer = new byte[NOTICE_BYTES];
        try
        {
            await _connection.ConfigureAwait(false);
            lock (_writeLock)
            {
                if (_cancelPending) _pipe.WriteByte((byte)Notice.Cancel);
            }

            await _Next(buffer, receive, Enum.GetValues<Notice>().Length).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        catch (ObjectDisposedException) { }
        finally
        {
            if (!_stop.IsCancellationRequested) receive(Notice.Cancel);
        }
    }

    private async Task _Next(byte[] buffer, Action<Notice> receive, int remaining)
    {
        const int END = 0, CURRENT_NOTICE = 1;
        if (remaining <= END) return;

        if (await _pipe.ReadAsync(buffer, _stop.Token).ConfigureAwait(false) != NOTICE_BYTES) return;

        var notice = (Notice)buffer[SIGNAL_INDEX];
        if (notice == Notice.Cancel) return;

        receive(notice);
        await _Next(buffer, receive, remaining - CURRENT_NOTICE).ConfigureAwait(false);
    }

    public bool Send(Notice notice)
    {
        try
        {
            lock (_writeLock)
            {
                if (_connection.IsCompletedSuccessfully) _pipe.WriteByte((byte)notice);
                else if (notice == Notice.Cancel) _cancelPending = true;
                else return false;
            }

            return true;
        }
        catch (IOException) { return false; }
        catch (InvalidOperationException) { return false; }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _pipe.Dispose();
        _reader.GetAwaiter().GetResult();
        _stop.Dispose();
    }
}
