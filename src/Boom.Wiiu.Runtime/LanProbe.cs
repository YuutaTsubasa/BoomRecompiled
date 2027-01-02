using Boom.Ctr;

namespace Boom.Wiiu;

internal sealed class LanProbe : IDisposable
{
    private const UnixFileMode OWNER_READ_WRITE = (UnixFileMode)0b110_000_000;
    private const string LISTEN = "--probe-listen", JOIN = "--probe-join", PREFIX = "boom-lc-probe-v1";
    private const string ALIGN = "--probe-align", ALIGNED_PREFIX = "boom-lc-arrival-v1";
    private const string EVENTS = "--probe-pickups", EVENT_PREFIX = "boom-lc-pickups-v1";
    private const string RINGS = "--probe-rings", RING_PREFIX = "boom-lc-rings-v1";
    private const string INVITE = "lan.invite", INVALID = "Use one LAN probe role with a fixed replay route.";
    private const int CONNECT_MS = 120000, FRAME_MS = 60000;
    private const ulong NO_EXTENSION = 0;
    private const int SINGLE_ROLE = 1, INACTIVE = 0;
    internal static ulong StartupAllowance => Display.STORY != null && ReplayProbe.ACTIVE != null &&
        GameLaunch.Arguments.Any(arg => arg is LISTEN or JOIN) ? CONNECT_MS : NO_EXTENSION;

    private readonly bool _host;
    internal static volatile LanPickups? Pickups;
    private readonly Stream _stream;

    private readonly LanArrival? _arrival;
    private readonly LanRings? _rings;
    private readonly bool _authority;

    private LanProbe(string? address, bool align, bool rings, bool events)
    {
        _host = address != null;
        _authority = rings;
        _arrival = align ? new() : null;
        _rings = rings || events ? new() : null;
        var scheme = (events, rings, align) switch
        {
            (true, _, _) => EVENT_PREFIX,
            (_, true, _) => RING_PREFIX,
            (_, _, true) => ALIGNED_PREFIX,
            _ => PREFIX
        };
        using var timeout = new CancellationTokenSource(CONNECT_MS);
        _stream = (_host
            ? BotNetwork.Listen(BotNetwork.Parse(address), _Announce, timeout.Token, scheme)
            : BotNetwork.Read(File.ReadAllText(INVITE).Trim(), scheme).Connect(timeout.Token))
            .GetAwaiter().GetResult();
        _stream.ReadTimeout = FRAME_MS;
        _stream.WriteTimeout = FRAME_MS;
        if (events) Pickups = new(Log.Write);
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

        var rings = args.Contains(RINGS);
        var events = args.Contains(EVENTS);
        var align = args.Contains(ALIGN);
        if (rings && (!align || Runtime.Coop?.RingProbeSupported != true)) throw new InvalidOperationException(INVALID);

        if (events && (!align || rings || Runtime.Coop?.PickupProbeSupported != true)) throw new InvalidOperationException(INVALID);

        return new(join ? null : args[listen + 1], align, rings, events);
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
        var exchange = LanFrame.Exchange(_stream, _host, new(frame, sample, pad), Log.Write);
        if (_rings != null)
        {
            var observed = Runtime.Coop?.CanReadRings == true && sample.Heroes != null;
            Pickups?.Sample(observed ? frame : INACTIVE);
            var stat = observed ? LanRingStat.Read() : null;
            _rings.Exchange(_stream, _host, frame, stat?.Count,
                _authority ? (before, after) => stat!.Value.Apply(before, after) : null, Log.Write);
        }

        if (exchange is not { } pair) return;

        _Apply(pair.Host, pair.Guest);
    }

    private static void _Apply(RemotePad host, RemotePad guest)
    {
        const int secondPlayer = 0;
        Misc.ScriptButtons = host.Buttons;
        Misc.SetSticks(host.Lx, host.Ly, host.Rx, host.Ry);
        Misc.SetExtraPad(secondPlayer, true, guest.Buttons, guest.Lx, guest.Ly, guest.Rx, guest.Ry);
    }

    public void Dispose()
    {
        Pickups = null;
        _stream.Dispose();
    }
}
