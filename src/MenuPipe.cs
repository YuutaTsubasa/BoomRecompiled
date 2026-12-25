using System.IO.Pipes;

namespace Boom.Launcher;

internal sealed class MenuPipe : IDisposable
{
    internal const string SETTINGS = "BOOM_SETTINGS_SESSION";
    internal enum Notice : byte { Cancel, Title, Parked, Activate, Ready, Single, Inset, SideBySide, Windows, DualFullscreen }

    // The runtime requests Settings with its current layout. The picker replies with the chosen layout.
    internal static Notice Layout(ScreenMode mode) => Notice.Single + (byte)mode;
    internal static bool TryLayout(Notice notice, out ScreenMode mode)
    {
        mode = (ScreenMode)(notice - Notice.Single);
        return Enum.IsDefined(mode);
    }
    private const int SINGLE_CLIENT = 1, NOTICE_BYTES = 1, SIGNAL_INDEX = 0, CONNECT_MS = 5000;
    private const string LOCAL = ".";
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

    public static MenuPipe Listen(string name, Action<Notice> receive) =>
        new(new NamedPipeServerStream(name, PipeDirection.InOut, SINGLE_CLIENT, PipeTransmissionMode.Byte, OPTIONS), receive);

    public static MenuPipe Connect(string name, Action<Notice> receive)
    {
        var client = new NamedPipeClientStream(LOCAL, name, PipeDirection.InOut, OPTIONS);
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

            while (await _pipe.ReadAsync(buffer, _stop.Token).ConfigureAwait(false) == NOTICE_BYTES)
            {
                var notice = (Notice)buffer[SIGNAL_INDEX];
                if (notice == Notice.Cancel) return;

                receive(notice);
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        catch (ObjectDisposedException) { }
        finally
        {
            if (!_stop.IsCancellationRequested) receive(Notice.Cancel);
        }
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
