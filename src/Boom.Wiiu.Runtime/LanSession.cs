using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using Boom.Ctr;

namespace Boom.Wiiu;

internal sealed class LanSession(string? host, string? join) : IDisposable
{
    private const int AUTO_PORT = 0;
    private const string INVALID = "Choose one LAN role and a private IPv4 network.";
    private static readonly string? HOST = Environment.GetEnvironmentVariable(LanRoom.HOST);
    private static readonly string? JOIN = Environment.GetEnvironmentVariable(LanRoom.JOIN);
    internal static bool Requested => HOST != null || JOIN != null;
    internal static LanSession? Create() => Requested ? new(HOST, JOIN) : null;

    private readonly CancellationTokenSource _stop = new();
    private string? _invitation;
    internal bool Hosting => host != null;
    internal string? TakeInvitation() => Interlocked.Exchange(ref _invitation, null);

    private static IPEndPoint _Bind(string address)
    {
        if (address != LanRoom.ENABLED) return BotNetwork.Parse(address);

        var local = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
            .Select(n => n.GetIPProperties())
            .OrderByDescending(p => p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
            .SelectMany(p => p.UnicastAddresses)
            .Select(a => a.Address)
            .FirstOrDefault(a => BotNetwork.IsLocal(a) && !IPAddress.IsLoopback(a));
        return new(local ?? throw new InvalidOperationException(INVALID), AUTO_PORT);
    }

    internal Stream Connect()
    {
        if ((host == null) == (join == null)) throw new InvalidOperationException(INVALID);

        var stop = _stop.Token;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
        timeout.CancelAfter(LanRoom.CONNECT_MS);
        var stream = (host != null
            ? BotNetwork.Listen(_Bind(host), code => Interlocked.Exchange(ref _invitation, code), timeout.Token, LanRoom.PREFIX)
            : BotNetwork.Read(join, LanRoom.PREFIX).Connect(timeout.Token)).GetAwaiter().GetResult();
        stop.Register(stream.Dispose);
        stop.ThrowIfCancellationRequested();
        return stream;
    }

    internal static void CheckVersion(Stream stream, ReadOnlySpan<byte> code)
    {
        const string mismatch = "The two LC executables do not match.";
        var local = SHA256.HashData(code);
        Span<byte> remote = stackalloc byte[SHA256.HashSizeInBytes];
        stream.Write(local);
        stream.ReadExactly(remote);
        if (!remote.SequenceEqual(local)) throw new InvalidDataException(mismatch);
    }

    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();
    }
}
