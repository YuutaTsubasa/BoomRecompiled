using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Boom.Ctr;

internal sealed class BotNetwork(IPEndPoint endpoint, string pin, byte[] ticket)
{
    internal const string INVALID = "Choose one FI mode. Use --fi-listen privateIPv4:port or --fi-connect with a private invitation.";
    private const string PREFIX = "boom-fi-v1", SUBJECT = "CN=boom-fi", TARGET = "boom-fi";
    private const char SEPARATOR = '~';
    private const int PIN_CHARS = 64, KEY_BYTES = 32, SINGLE = 1, MAX_CODE = 192;
    private const byte OK = 1;

    internal static IPEndPoint Parse(string? address)
    {
        const int minPort = 1024;
        if (address == null || !IPEndPoint.TryParse(address, out var result) ||
            result.ToString() != address || result.Port < minPort || !IsLocal(result.Address))
            throw new ArgumentException(INVALID);

        return result;
    }

    internal static bool IsLocal(IPAddress address)
    {
        const byte classA = 10, first = 172, low = 16, high = 31, home = 192, subnet = 168;
        return address.AddressFamily == AddressFamily.InterNetwork &&
            (IPAddress.IsLoopback(address) || address.GetAddressBytes() is
                [classA, ..] or [first, >= low and <= high, ..] or [home, subnet, ..]);
    }

    internal static BotNetwork Read(string? code, string prefix = PREFIX)
    {
        if (code is not { Length: <= MAX_CODE } ||
            code.Split(SEPARATOR) is not [var scheme, var address, { Length: PIN_CHARS } hash, var secret] ||
            scheme != prefix ||
            !hash.All(char.IsAsciiHexDigit)) throw new ArgumentException(INVALID);

        var key = new byte[KEY_BYTES];
        if (!Convert.TryFromBase64String(secret, key, out var size) || size != KEY_BYTES)
            throw new ArgumentException(INVALID);

        return new(Parse(address), hash, key);
    }

    private static X509Certificate2 _Certificate()
    {
        const int validMinutes = 5;
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest(SUBJECT, key, HashAlgorithmName.SHA256);
        var now = DateTimeOffset.UtcNow;
        var certificate = request.CreateSelfSigned(now.AddMinutes(-validMinutes), now.AddMinutes(validMinutes));
        if (!OperatingSystem.IsWindows()) return certificate;

        using (certificate) return X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pkcs12), null);
    }

    internal static async Task<Stream> Listen(IPEndPoint bind, Action<string> announce, CancellationToken token, string prefix = PREFIX)
    {
        using var certificate = _Certificate();
        using var listener = new TcpListener(bind);
        listener.Start(SINGLE);
        var key = RandomNumberGenerator.GetBytes(KEY_BYTES);
        var hash = certificate.GetCertHashString(HashAlgorithmName.SHA256);
        announce(string.Join(SEPARATOR, prefix, listener.LocalEndpoint.ToString(), hash, Convert.ToBase64String(key)));
        var peer = await listener.AcceptSocketAsync(token).ConfigureAwait(false);
        listener.Stop();
        return await _Authenticate(peer, async tls =>
        {
            await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
            {
                ServerCertificate = certificate
            }, token).ConfigureAwait(false);
            var received = new byte[KEY_BYTES];
            await tls.ReadExactlyAsync(received, token).ConfigureAwait(false);
            if (!CryptographicOperations.FixedTimeEquals(received, key)) throw new AuthenticationException();

            await tls.WriteAsync(new byte[] { OK }, token).ConfigureAwait(false);
        }).ConfigureAwait(false);
    }

    internal async Task<Stream> Connect(CancellationToken token)
    {
        var peer = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        try { await peer.ConnectAsync(endpoint, token).ConfigureAwait(false); }
        catch
        {
            peer.Dispose();
            throw;
        }

        return await _Authenticate(peer, async tls =>
        {
            await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
            {
                TargetHost = TARGET,
                CertificateChainPolicy = new X509ChainPolicy { DisableCertificateDownloads = true },
                RemoteCertificateValidationCallback = (_, certificate, _, _) =>
                    certificate?.GetCertHashString(HashAlgorithmName.SHA256) == pin
            }, token).ConfigureAwait(false);
            await tls.WriteAsync(ticket, token).ConfigureAwait(false);
            var reply = new byte[SINGLE];
            await tls.ReadExactlyAsync(reply, token).ConfigureAwait(false);
            if (reply[0] != OK) throw new AuthenticationException();
        }).ConfigureAwait(false);
    }

    private static async Task<Stream> _Authenticate(Socket peer, Func<SslStream, Task> validate)
    {
        SslStream? tls = null;
        try
        {
            if (peer.RemoteEndPoint is not IPEndPoint remote || !IsLocal(remote.Address))
                throw new AuthenticationException();

            peer.NoDelay = true;
            tls = new SslStream(new NetworkStream(peer, ownsSocket: true));
            await validate(tls).ConfigureAwait(false);
            return tls;
        }
        catch
        {
            tls?.Dispose();
            peer.Dispose();
            throw;
        }
    }
}
