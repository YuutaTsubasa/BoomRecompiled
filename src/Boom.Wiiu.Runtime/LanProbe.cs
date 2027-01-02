using Boom.Ctr;

namespace Boom.Wiiu;

internal sealed class LanProbe : IDisposable
{
    private const UnixFileMode OWNER_READ_WRITE = (UnixFileMode)0b110_000_000;
    private const string LISTEN = "--probe-listen", JOIN = "--probe-join", PREFIX = "boom-lc-probe-v1";
    private const string ALIGN = "--probe-align", ALIGNED_PREFIX = "boom-lc-arrival-v1";
    private const string INVITE = "lan.invite", INVALID = "Use one LAN probe role with a fixed replay route.";
    private const int CONNECT_MS = 120000, FRAME_MS = 60000;
    private const ulong NO_EXTENSION = 0;
    private const int SINGLE_ROLE = 1;
    internal static ulong StartupAllowance => Display.STORY != null && ReplayProbe.ACTIVE != null &&
        GameLaunch.Arguments.Any(arg => arg is LISTEN or JOIN) ? CONNECT_MS : NO_EXTENSION;

    private readonly bool _host;
    private readonly Stream _stream;

    private readonly LanArrival? _arrival;

    private LanProbe(string? address, bool align)
    {
        _host = address != null;
        _arrival = align ? new() : null;
        var scheme = align ? ALIGNED_PREFIX : PREFIX;
        using var timeout = new CancellationTokenSource(CONNECT_MS);
        _stream = (_host
            ? BotNetwork.Listen(BotNetwork.Parse(address), _Announce, timeout.Token, scheme)
            : BotNetwork.Read(File.ReadAllText(INVITE).Trim(), scheme).Connect(timeout.Token))
            .GetAwaiter().GetResult();
        _stream.ReadTimeout = FRAME_MS;
        _stream.WriteTimeout = FRAME_MS;
    }

    private static void _Announce(string code)
    {
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = OWNER_READ_WRITE;
        using var writer = new StreamWriter(new FileStream(INVITE, options));
        writer.WriteLine(code);
    }

    internal static LanProbe? Open(bool interactive)
    {
        var args = GameLaunch.Arguments;
        var listen = Array.IndexOf(args, LISTEN);
        var join = args.Contains(JOIN);
        if (listen < 0 && !join) return null;

        if (interactive || ReplayProbe.ACTIVE == null || args.Count(arg => arg is LISTEN or JOIN) != SINGLE_ROLE ||
            listen + 1 >= args.Length || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(RemotePlay.SETTING)))
            throw new InvalidOperationException(INVALID);

        return new(join ? null : args[listen + 1], args.Contains(ALIGN));
    }

    internal int? Tick(int swap)
    {
        if (_arrival == null) return swap;

        var tick = _arrival.Tick(swap, ReplayProbe.ACTIVE!.Sample.Heroes != null, _stream, Log.Write);
        if (tick == null) _Apply(default, default);
        return tick;
    }

    internal void Advance(int frame, PadStep? step)
    {
        if (step is { Touch: not null } or { Until: not null }) throw new InvalidOperationException(INVALID);

        RemotePad? pad = step is { } s ? new(s.Buttons, s.Lx, s.Ly, s.Rx, s.Ry) : null;
        var sample = ReplayProbe.ACTIVE!.Sample;
        if (LanFrame.Exchange(_stream, _host, new(frame, sample, pad), Log.Write) is not { } pair) return;

        _Apply(pair.Host, pair.Guest);
    }

    private static void _Apply(RemotePad host, RemotePad guest)
    {
        const int secondPlayer = 0;
        Misc.ScriptButtons = host.Buttons;
        Misc.SetSticks(host.Lx, host.Ly, host.Rx, host.Ry);
        Misc.SetExtraPad(secondPlayer, true, guest.Buttons, guest.Lx, guest.Ly, guest.Rx, guest.Ry);
    }

    public void Dispose() => _stream.Dispose();
}
