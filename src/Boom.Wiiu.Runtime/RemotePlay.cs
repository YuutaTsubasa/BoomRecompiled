using System.Buffers.Binary;
using System.Net;
using System.Net.WebSockets;
using static BitHelper;

namespace Boom.Wiiu;

internal readonly record struct RemotePad(uint Buttons, float Lx, float Ly, float Rx, float Ry)
{
    internal const int BYTES = 8;
    private const int LX = 4, LY = 5, RX = 6, RY = 7;

    private static float _Axis(byte value)
    {
        const int minimum = -127;
        return Math.Max(minimum, (int)unchecked((sbyte)value)) / (float)sbyte.MaxValue;
    }

    internal void Encode(Span<byte> data)
    {
        static byte Axis(float value) => unchecked((byte)(sbyte)MathF.Round(value * sbyte.MaxValue));
        BinaryPrimitives.WriteUInt32LittleEndian(data, Buttons);
        data[LX] = Axis(Lx);
        data[LY] = Axis(Ly);
        data[RX] = Axis(Rx);
        data[RY] = Axis(Ry);
    }

    internal static RemotePad Decode(ReadOnlySpan<byte> data)
    {
        const uint buttons = 0x6fffc;
        return new(Mask(BinaryPrimitives.ReadUInt32LittleEndian(data), buttons),
            _Axis(data[LX]), _Axis(data[LY]), _Axis(data[RX]), _Axis(data[RY]));
    }
}

internal sealed class RemotePlay : IDisposable
{
    internal sealed class Seat
    {
        private readonly Lock _gate = new();
        private bool _available, _joined;
        private long _updated;
        private RemotePad? _pad;

        internal bool Join()
        {
            lock (_gate)
            {
                if (_joined || !_available) return false;

                _joined = true;
                return true;
            }
        }

        internal void Leave()
        {
            lock (_gate)
            {
                _joined = false;
                if (_pad == null) return;

                _pad = new RemotePad();
            }
        }

        internal bool Update(RemotePad value, long now)
        {
            lock (_gate)
            {
                if (!_joined || !_available) return false;

                _pad = value;
                _updated = now;
                return true;
            }
        }

        internal RemotePad? Poll(bool available, bool captured, long now)
        {
            const int neutralMs = 300;
            lock (_gate)
            {
                _available = available;
                var age = now - _updated;
                if (!available) _pad = null;
                if (_pad == null) return null;

                return captured || age >= neutralMs ? new RemotePad() : _pad;
            }
        }
    }

    internal string Address => _origin + PATH;

    internal const string SETTING = "BOOM_REMOTE_PLAY";
    private const string LOGO = "/Boom-Logo.png", SCENE = "/Boom-Scene.png";
    private const string PAGE = "Boom.Remote.html", HOST = "http://127.0.0.1:", PATH = "/";
    private const string PROTOCOL = "boom-lc-v1", ORIGIN = "Origin", GET = "GET", HTML = "text/html; charset=utf-8";
    private const int FIRST = 0, NEXT = 1, FIRST_GUEST = 2, LAST_GUEST = 4, MIN_PORT = 1024;
    private const char SLASH = '/', ZERO = '0';
    private const int DENIED = 403, BUSY = 409, GONE = 404;
    private readonly HttpListener _listener = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly Seat[] _seats = [new(), new(), new()];
    private readonly string _origin;
    private readonly Task _accept;

    internal static RemotePlay? Start(string? value, Action<string> log)
    {
        const string running = "[remote] Open ", failed = "[remote] Cannot start the local controller page: ";
        if (OperatingSystem.IsIOS() || OperatingSystem.IsAndroid() ||
            !ushort.TryParse(value, out var port) || port < MIN_PORT) return null;

        try
        {
            var session = new RemotePlay(port);
            log(running + session._origin);
            return session;
        }
        catch (Exception ex) when (ex is HttpListenerException or NotSupportedException or InvalidOperationException)
        {
            log(failed + ex.Message);
            return null;
        }
    }

    private RemotePlay(ushort port)
    {
        _origin = HOST + port;
        _listener.Prefixes.Add(_origin + PATH);
        try { _listener.Start(); }
        catch
        {
            _listener.Close();
            _stop.Dispose();
            throw;
        }

        _accept = _Listen(_stop.Token);
    }

    internal RemotePad? Poll(int channel, bool available, bool captured) =>
        _seats[channel].Poll(available, captured, Environment.TickCount64);

    private async Task _Listen(CancellationToken token)
    {
        try
        {
            await Enumerable.InfiniteSequence(FIRST, NEXT).ToAsyncEnumerable().FirstAsync(async (index, cancel) =>
            {
                var context = await _listener.GetContextAsync().ConfigureAwait(false);
                _ = _Handle(context, cancel);
                return cancel.IsCancellationRequested;
            }, token).ConfigureAwait(false);
        }
        catch (Exception e) when (token.IsCancellationRequested && e is HttpListenerException or ObjectDisposedException or OperationCanceledException) { }
    }

    private async Task _Handle(HttpListenerContext context, CancellationToken token)
    {
        var request = context.Request;
        var response = context.Response;
        try
        {
            if (!request.IsLocal || request.HttpMethod != GET || request.Url?.GetLeftPart(UriPartial.Authority) != _origin)
                response.StatusCode = DENIED;
            else if (!request.IsWebSocketRequest)
                await _Content(request.RawUrl, response, token).ConfigureAwait(false);
            else if (request.Headers[ORIGIN] != _origin)
                response.StatusCode = DENIED;
            else if (request.RawUrl is [SLASH, var digit] && digit - ZERO is >= FIRST_GUEST and <= LAST_GUEST)
            {
                var seat = _seats[digit - ZERO - FIRST_GUEST];
                if (!seat.Join()) response.StatusCode = BUSY;
                else
                {
                    await _Play(context, seat, token).ConfigureAwait(false);
                    return;
                }
            }
            else response.StatusCode = GONE;
            response.Close();
        }
        catch (Exception e) when (e is HttpListenerException or WebSocketException or IOException or UnauthorizedAccessException or
            OperationCanceledException or InvalidOperationException or ArgumentException)
        {
            response.Abort();
        }
    }

    private static async Task _Content(string? path, HttpListenerResponse response, CancellationToken token)
    {
        if (path == PATH) await _Page(response, token).ConfigureAwait(false);
        else if (path is LOGO or SCENE) await _Artwork(path, response, token).ConfigureAwait(false);
        else response.StatusCode = GONE;
    }

    private static async Task _Artwork(string path, HttpListenerResponse response, CancellationToken token)
    {
        const string variable = "BOOM_REMOTE_LOGO", name = "Boom-Logo.png", type = "image/png";
        const string policy = "Cross-Origin-Resource-Policy", local = "same-origin";
        const int limit = 5 * 1024 * 1024, slash = 1;
        var source = Environment.GetEnvironmentVariable(variable);
        if (source == null || !Path.IsPathFullyQualified(source) || Path.GetFileName(source) != name)
        {
            response.StatusCode = GONE;
            return;
        }

        var file = Path.Combine(Path.GetDirectoryName(source)!, path[slash..]);
        if (!File.Exists(file) || new FileInfo(file).Length > limit)
        {
            response.StatusCode = GONE;
            return;
        }

        response.Headers[policy] = local;
        response.ContentType = type;
        using var image = File.OpenRead(file);
        response.ContentLength64 = image.Length;
        await image.CopyToAsync(response.OutputStream, token).ConfigureAwait(false);
    }

    private static async Task _Page(HttpListenerResponse response, CancellationToken token)
    {
        const string frame = "X-Frame-Options", deny = "DENY", cache = "Cache-Control", noCache = "no-store";
        using var page = typeof(RemotePlay).Assembly.GetManifestResourceStream(PAGE)!;
        response.ContentType = HTML;
        response.Headers[frame] = deny;
        response.Headers[cache] = noCache;
        response.ContentLength64 = page.Length;
        await page.CopyToAsync(response.OutputStream, token).ConfigureAwait(false);
    }

    private static async Task _Play(HttpListenerContext context, Seat seat, CancellationToken token)
    {
        try
        {
            var session = await context.AcceptWebSocketAsync(PROTOCOL).ConfigureAwait(false);
            using var socket = session.WebSocket;
            using var idle = CancellationTokenSource.CreateLinkedTokenSource(token);
            var data = new byte[RemotePad.BYTES];
            const int timeoutMs = 3000;
            await Enumerable.InfiniteSequence(FIRST, NEXT).ToAsyncEnumerable().FirstAsync(async (_, cancel) =>
            {
                idle.CancelAfter(timeoutMs);
                var packet = await socket.ReceiveAsync(data.AsMemory(), cancel).ConfigureAwait(false);
                return packet.MessageType != WebSocketMessageType.Binary || !packet.EndOfMessage ||
                    packet.Count != data.Length || !seat.Update(RemotePad.Decode(data), Environment.TickCount64);
            }, idle.Token).ConfigureAwait(false);
        }
        finally { seat.Leave(); }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Close();
        _accept.GetAwaiter().GetResult();
        _stop.Dispose();
    }
}
