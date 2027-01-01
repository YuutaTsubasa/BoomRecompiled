using System.Buffers.Binary;
using System.IO.Pipes;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Threading.Channels;

namespace Boom.Ctr;

internal sealed class BotWire : IDisposable
{
    internal const int MAX_PACKET = 2048;
    private const int START = 0, DEPTH = 128, TIMEOUT_MS = 60000, HEADER = sizeof(ushort), SINGLE = 1;
    private const string LOCAL = ".", PIPE_NAME = "boom-fi-{0:N}", MAC_PREFIX = "/tmp/";
    private static readonly PipeOptions OPTIONS = BitHelper.Combine(PipeOptions.Asynchronous, PipeOptions.CurrentUserOnly);
    private readonly Channel<byte[]> _incoming = Channel.CreateBounded<byte[]>(DEPTH);
    private readonly Channel<byte[]> _outgoing = Channel.CreateBounded<byte[]>(DEPTH);
    private readonly CancellationTokenSource _stop = new();
    internal Task Completion { get; }

    internal BotWire(Guid session, bool server) : this(token => _Pipe(session, server, token)) { }

    internal BotWire(Func<CancellationToken, Task<Stream>> connect) => Completion = _Run(connect, _stop.Token);

    private static async Task<Stream> _Pipe(Guid session, bool server, CancellationToken token)
    {
        var name = string.Format(PIPE_NAME, session);
        if (OperatingSystem.IsMacOS()) name = MAC_PREFIX + name;
        PipeStream pipe = server
            ? new NamedPipeServerStream(name, PipeDirection.InOut, SINGLE, PipeTransmissionMode.Byte, OPTIONS)
            : new NamedPipeClientStream(LOCAL, name, PipeDirection.InOut, OPTIONS);
        try
        {
            if (pipe is NamedPipeServerStream listener) await listener.WaitForConnectionAsync(token).ConfigureAwait(false);
            else await ((NamedPipeClientStream)pipe).ConnectAsync(token).ConfigureAwait(false);
            return pipe;
        }
        catch
        {
            pipe.Dispose();
            throw;
        }
    }

    internal bool Send(byte[] message) => message.Length is > 0 and <= MAX_PACKET && _outgoing.Writer.TryWrite(message);
    internal bool Receive(out byte[]? message) => _incoming.Reader.TryRead(out message);

    internal async Task Listen(Action<byte[]> receive)
    {
        await _incoming.Reader.ReadAllAsync().FirstOrDefaultAsync((message, _) =>
        {
            receive(message);
            return ValueTask.FromResult(false);
        }).ConfigureAwait(false);
    }

    private async Task _Run(Func<CancellationToken, Task<Stream>> connect, CancellationToken token)
    {
        try
        {
            using var joining = CancellationTokenSource.CreateLinkedTokenSource(token);
            joining.CancelAfter(TIMEOUT_MS);
            using var pipe = await connect(joining.Token).ConfigureAwait(false);

            using var connected = CancellationTokenSource.CreateLinkedTokenSource(token);
            var input = _Read(pipe, connected.Token);
            var output = _Write(pipe, connected.Token);
            await Task.WhenAny(input, output).ConfigureAwait(false);
            await connected.CancelAsync().ConfigureAwait(false);
            await Task.WhenAll(input, output).ConfigureAwait(false);
        }
        catch (Exception error) when (error is OperationCanceledException or IOException or UnauthorizedAccessException or
            SocketException or AuthenticationException or System.Security.Cryptography.CryptographicException) { }
        finally
        {
            _outgoing.Writer.TryComplete();
            _incoming.Writer.TryComplete();
        }
    }

    private async Task _Read(Stream stream, CancellationToken token)
    {
        var header = new byte[HEADER];
        const long first = 1, step = 1;
        await Enumerable.InfiniteSequence(first, step).ToAsyncEnumerable().FirstAsync(async (_, cancellation) =>
        {
            await stream.ReadExactlyAsync(header, cancellation).ConfigureAwait(false);
            var length = BinaryPrimitives.ReadUInt16LittleEndian(header);
            if (length is 0 or > MAX_PACKET) return true;

            var body = new byte[length];
            await stream.ReadExactlyAsync(body, cancellation).ConfigureAwait(false);
            return !_incoming.Writer.TryWrite(body);
        }, token).ConfigureAwait(false);
    }

    private async Task _Write(Stream stream, CancellationToken token)
    {
        var buffer = new byte[HEADER + MAX_PACKET];
        await _outgoing.Reader.ReadAllAsync(token).FirstOrDefaultAsync(async (message, cancellation) =>
        {
            BinaryPrimitives.WriteUInt16LittleEndian(buffer, (ushort)message.Length);
            message.CopyTo(buffer, HEADER);
            await stream.WriteAsync(buffer.AsMemory(START, HEADER + message.Length), cancellation).ConfigureAwait(false);
            return false;
        }, token).ConfigureAwait(false);
    }

    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();
    }
}
