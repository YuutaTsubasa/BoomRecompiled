using Boom.Ctr;

namespace Boom.Wiiu;

internal sealed class LanProbe : IDisposable
{
    private enum Mode { Basic, Aligned, Authority, Pickups, Fixed30, Resume, Physics, Serial }

    private const UnixFileMode OWNER_READ_WRITE = (UnixFileMode)0b110_000_000;
    internal const string JOIN = "--probe-join";
    private const string LISTEN = "--probe-listen", PREFIX = "boom-lc-probe-v1";
    private const string ALIGN = "--probe-align", ALIGNED_PREFIX = "boom-lc-arrival-v1";
    private const string EVENT_PREFIX = "boom-lc-pickups-v1";
    private const string LIVE_PREFIX = "boom-lc-live-v4";
    private const string SERIAL = "--probe-serial", SERIAL_PREFIX = "boom-lc-serial-v1";
    private const string PHYSICS = "--probe-physics", PHYSICS_PREFIX = "boom-lc-physics-v1";
    private const string RESUME = "--probe-resume", RESUME_PREFIX = "boom-lc-resume-v1";
    private const string FIXED = "--probe-fixed30", FIXED_PREFIX = "boom-lc-fixed30-v1";
    private const string RINGS = "--probe-rings", RING_PREFIX = "boom-lc-rings-v1";
    private const string INVITE = "lan.invite", INVALID = "Use one LAN probe role with a fixed replay route.";
    private const int CONNECT_MS = 120000, FRAME_MS = 60000;
    private const ulong NO_EXTENSION = 0;
    private const int SINGLE_ROLE = 1, INACTIVE = 0;
    internal static ulong StartupAllowance => LanSession.Requested ? LanRoom.CONNECT_MS : _ProbeAllowance();

    private static ulong _ProbeAllowance() => Display.STORY != null && ReplayProbe.ACTIVE != null &&
        GameLaunch.Arguments.Any(arg => arg is LISTEN or JOIN) ? CONNECT_MS : NO_EXTENSION;

    internal static bool DecisionsReady { get; set; }
    private readonly bool _host;
    internal static volatile LanPickups? Pickups;
    private readonly Stream _stream;

    private readonly LanLive? _live;
    private readonly LanResume? _resume;
    private (RemotePad Host, RemotePad Guest) _applied;
    private readonly LanArrival? _arrival;
    private readonly LanRings? _rings;
    private readonly bool _authority, _serial;

    private LanProbe(string? address, Mode mode, LanLive? live, LanSession? session = null)
    {
        _live = live;
        _host = session?.Hosting ?? address != null;
        _authority = mode == Mode.Authority;
        _serial = mode == Mode.Serial;
        _arrival = mode == Mode.Basic ? null : new();
        _rings = mode is Mode.Basic or Mode.Aligned ? null : new();
        _resume = mode is Mode.Resume or Mode.Physics or Mode.Serial ? new() : null;
        _stream = session?.Connect() ?? _ConnectProbe(address, mode, live);
        _stream.ReadTimeout = FRAME_MS;
        _stream.WriteTimeout = FRAME_MS;
        if (session != null) LanSession.CheckVersion(_stream, Runtime.Image.Code);
        if (mode is Mode.Pickups or Mode.Fixed30 or Mode.Resume or Mode.Physics or Mode.Serial)
            Pickups = new(session == null ? Log.Write : null, mode != Mode.Pickups, _resume != null, mode switch
            {
                Mode.Physics => new(),
                Mode.Serial => new(serial: true),
                _ => null
            }, syncPause: live != null);
    }

    private static Stream _ConnectProbe(string? address, Mode mode, LanLive? live)
    {
        var scheme = mode switch
        {
            Mode.Serial => live == null ? SERIAL_PREFIX : LIVE_PREFIX,
            Mode.Physics => PHYSICS_PREFIX,
            Mode.Resume => RESUME_PREFIX,
            Mode.Fixed30 => FIXED_PREFIX,
            Mode.Pickups => EVENT_PREFIX,
            Mode.Authority => RING_PREFIX,
            Mode.Aligned => ALIGNED_PREFIX,
            Mode.Basic => PREFIX,
            _ => throw new InvalidOperationException(INVALID)
        };
        using var timeout = new CancellationTokenSource(CONNECT_MS);
        return (address != null
            ? BotNetwork.Listen(BotNetwork.Parse(address), _Announce, timeout.Token, scheme)
            : BotNetwork.Read(File.ReadAllText(INVITE).Trim(), scheme).Connect(timeout.Token))
            .GetAwaiter().GetResult();
    }

    private static void _Announce(string code)
    {
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = OWNER_READ_WRITE;
        using var writer = new StreamWriter(new FileStream(INVITE, options));
        writer.WriteLine(code);
    }

    internal static LanProbe? Open(bool interactive, LanLive? live, LanSession? session)
    {
        var args = GameLaunch.Arguments;
        if (session != null) return _OpenSession(args, session, live);

        var listen = Array.IndexOf(args, LISTEN);
        var join = args.Contains(JOIN);
        if (listen < 0 && !join && live == null) return null;

        if (interactive || ReplayProbe.ACTIVE == null || args.Count(arg => arg is LISTEN or JOIN) != SINGLE_ROLE ||
            listen + 1 >= args.Length)
            throw new InvalidOperationException(INVALID);

        var mode = _Mode(args);
        if (live != null && (mode != Mode.Serial || !DecisionsReady || Runtime.Coop?.PauseProbeSupported != true))
            throw new InvalidOperationException(INVALID);

        return new(join ? null : args[listen + 1], mode, live);
    }

    private static LanProbe _OpenSession(string[] args, LanSession session, LanLive? live)
    {
        const string unsupported = "Unsupported LC LAN configuration.";
        const string probe = "--probe-", scripted = "--step-input", replay = "--replay-probe";
        if (live == null || !DecisionsReady || Runtime.Coop?.PauseProbeSupported != true ||
            args.Any(arg => arg is scripted or replay || arg.StartsWith(probe, StringComparison.Ordinal)))
            throw new InvalidOperationException(unsupported);

        MenuStartup.PauseGame(true);
        try
        {
            var connection = new LanProbe(null, Mode.Serial, live, session);
            live.Start();
            return connection;
        }
        finally { MenuStartup.PauseGame(false); }
    }

    private static Mode _Mode(string[] args)
    {
        var mode = (args.Contains(ALIGN), args.Contains(RINGS), LanPickups.REQUESTED, args.Contains(FIXED)) switch
        {
            (false, false, false, false) => Mode.Basic,
            (true, false, false, false) => Mode.Aligned,
            (true, true, false, false) when Runtime.Coop?.RingProbeSupported == true => Mode.Authority,
            (true, false, true, var step) when Runtime.Coop?.PickupProbeSupported == true =>
                step ? Mode.Fixed30 : Mode.Pickups,
            _ => throw new InvalidOperationException(INVALID)
        };
        if (args.Contains(RESUME)) mode = mode == Mode.Fixed30 ? Mode.Resume : throw new InvalidOperationException(INVALID);

        var physics = args.Contains(PHYSICS);
        var serial = args.Contains(SERIAL);
        if (!physics && !serial) return mode;

        if (physics && serial || mode != Mode.Resume || Runtime.Coop?.PhysicsProbeSupported != true)
            throw new InvalidOperationException(INVALID);

        return serial ? Mode.Serial : Mode.Physics;
    }

    internal PadStep Prepare(PadStep step)
    {
        if (!_serial) return step;

        return _resume!.Prepare(_live?.Prepare(step) ?? step);
    }

    private int? _WaitForStep(int current)
    {
        var probe = Pickups ?? throw new InvalidOperationException(INVALID);
        probe.Physics!.Finish();
        return _resume!.WaitForStep(current, probe.Clock.Advancing, _applied == default, _stream, Log.Write);
    }

    internal int? Tick(int swap)
    {
        if (_arrival == null) return swap;

        var ready = LanSession.Requested ? Runtime.Coop?.HasRoster == true : ReplayProbe.ACTIVE!.Sample.Heroes != null;
        var tick = _arrival.Tick(swap, ready, _stream, Log.Write);
        if (tick is not { } current)
        {
            _Apply(default, default);
            return null;
        }

        if (_resume == null) return current;

        if (_resume.Waiting) return _WaitForStep(current);

        var playing = LanSession.Requested ? Runtime.Coop?.Active == true : ReplayProbe.ACTIVE!.Sample.Coop;
        var observed = playing && Runtime.Coop?.CanReadRings == true;
        var clock = observed ? Pickups?.Clock : null;
        var paused = clock?.Paused;
        var canWait = _applied == default || _live != null && clock != null &&
            LanResume.CanHold(_applied, paused, clock.Advancing);
        return _resume.Tick(current, paused, canWait, _stream, Log.Write);
    }

    internal void Play(int frame)
    {
        var local = _live!.Take(Environment.TickCount64);
        _applied = LanFrame.ExchangeLive(_stream, _host, frame, local);
        var ready = Runtime.Coop is { CanReadRings: true, HasRoster: true };
        Pickups!.Sample(ready ? frame : INACTIVE);
        _Apply(_applied.Host, _applied.Guest);
    }

    internal void Advance(int frame, PadStep? step)
    {
        if (step is { Touch: not null } or { Until: not null }) throw new InvalidOperationException(INVALID);

        var active = _live is { Active: true } && step.HasValue;
        RemotePad? pad = step switch
        {
            null => null,
            _ when active => _live!.Take(Environment.TickCount64),
            { } s => new(s.Buttons, s.Lx, s.Ly, s.Rx, s.Ry)
        };
        var sample = ReplayProbe.ACTIVE!.Sample;
        var exchange = LanFrame.Exchange(_stream, _host, new(frame, sample, pad, active), Log.Write);
        if (_rings != null)
        {
            var observed = Runtime.Coop?.CanReadRings == true && sample.Heroes != null;
            Pickups?.Sample(observed ? frame : INACTIVE);
            var stat = observed ? LanRingStat.Read() : null;
            _rings.Exchange(_stream, _host, frame, stat?.Count,
                _authority ? (before, after) => stat!.Value.Apply(before, after) : null, Log.Write);
        }

        if (exchange is not { } pair) return;

        if (_resume != null) _applied = pair;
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
