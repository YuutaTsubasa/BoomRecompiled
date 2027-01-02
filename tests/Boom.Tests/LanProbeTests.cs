using System.Net;
using BotNetwork = Boom.Ctr.BotNetwork;
using Boom.Wiiu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static partial class LanProbeTests
{
    private const int TIMEOUT_MS = 5000, FRAME = 42, DIGEST_LENGTH = 64, AUTOMATIC = 0;
    private const string GUEST = "guest=";
    private const string PREFIX = "boom-lc-probe-v1", ONE_SAMPLE = "heroes=one-sided";
    private const int TRUNCATE = 1;
    private const string WAIT_FOR_RESUME = "1 @resume";
    private static readonly PadStep MARKER = PadStep.Parse(WAIT_FOR_RESUME, _ => VpadButtons.A);
    private static readonly string HASH = new('A', DIGEST_LENGTH);
    private static readonly LanSample SAMPLE = new(FRAME, HASH, null);
    private static readonly RemotePad P1 = new(VpadButtons.A, 1, -1, 0, 0);
    private static readonly RemotePad P2 = new(VpadButtons.B, 0, 0, -1, 1);

    internal static void Physics()
    {
        const uint worker = 0x2000, other = 0x4000;
        const string placement = "[placement-v1] after=0 waited=False";
        var probe = new LanPhysics();
        Equal(false, probe.Join(AUTOMATIC));
        probe.Signal(worker);
        probe.Idle(other);
        probe.Finish(AUTOMATIC);
        Throws<InvalidDataException>(() => probe.Join(AUTOMATIC));
        probe.Idle(worker);
        Equal(false, probe.Join(AUTOMATIC));

        var log = new List<string>();
        var serial = new LanPhysics(serial: true);
        serial.Signal(worker);
        Throws<InvalidDataException>(() => serial.Finish(AUTOMATIC));
        serial.Idle(worker);
        serial.Finish(AUTOMATIC);

        var pickups = new LanPickups(log.Add, physics: new());
        pickups.BeforeDispatch(LanPhysics.SET_POSITION, other, worker, other, AUTOMATIC);
        pickups.BeforeDispatch(other, LanPhysics.PLACEMENT, worker, other, AUTOMATIC);
        new LanPickups(log.Add).BeforeDispatch(LanPhysics.SET_POSITION, LanPhysics.PLACEMENT, worker, other, AUTOMATIC);
        Equal(AUTOMATIC, log.Count);
        pickups.BeforeDispatch(LanPhysics.SET_POSITION, LanPhysics.PLACEMENT, worker, other, AUTOMATIC);
        Equal(placement, log.Single());
    }

    internal static void Pair()
    {
        using var timeout = new CancellationTokenSource(TIMEOUT_MS);
        var invite = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var listen = BotNetwork.Listen(new IPEndPoint(IPAddress.Loopback, AUTOMATIC), invite.SetResult, timeout.Token, PREFIX);
        var code = invite.Task.WaitAsync(timeout.Token).GetAwaiter().GetResult();
        Throws<ArgumentException>(() => BotNetwork.Read(code));
        using var guest = BotNetwork.Read(code, PREFIX).Connect(timeout.Token).GetAwaiter().GetResult();
        using var host = listen.GetAwaiter().GetResult();
        host.ReadTimeout = guest.ReadTimeout = TIMEOUT_MS;
        _Arrival(host, guest);
        _Resume(host, guest);
        _Anchored(host, guest);
        _Rings(host, guest);
        _Live(host, guest);
        _Versions(host, guest);
        _Play(host, guest);
        var sent = new List<string>();
        var received = new List<string>();
        var first = new LanFrame(FRAME, SAMPLE, P1);
        var second = new LanFrame(FRAME, SAMPLE with { Heroes = HASH }, P2);
        var other = Task.Run(() => LanFrame.Exchange(guest, false, second, received.Add));
        var pair = LanFrame.Exchange(host, true, first, sent.Add);
        Equal((P1, P2), pair!.Value);
        Equal(pair.Value, other.GetAwaiter().GetResult()!.Value);
        Equal(sent.Single(), received.Single());
        Equal(true, sent.Single().Contains(ONE_SAMPLE, StringComparison.Ordinal));

        var stop = first with { Number = FRAME + 1, Pad = null };
        var next = second with { Number = stop.Number };
        var mismatch = Task.Run(() => Throws<InvalidDataException>(
            () => LanFrame.Exchange(guest, false, next, received.Add)));
        Throws<InvalidDataException>(() => LanFrame.Exchange(host, true, stop, sent.Add));
        mismatch.GetAwaiter().GetResult();
    }

    private static void _Rings(Stream host, Stream guest)
    {
        const uint collected = 24, lagging = 21;
        var sender = new LanRings();
        var receiver = new LanRings();
        var changes = new List<(uint Previous, uint Target)>();
        var hostWrites = false;
        void Pair(uint? first, uint? second)
        {
            var pending = Task.Run(() => receiver.Exchange(guest, false, FRAME, second,
                (before, after) => changes.Add((before, after)), _ => { }));
            sender.Exchange(host, true, FRAME, first, (_, _) => hostWrites = true, _ => { });
            pending.GetAwaiter().GetResult();
        }

        Pair(null, lagging);
        Pair(collected, null);
        Pair(collected, collected);
        Pair(collected, lagging);
        Equal((lagging, collected), changes.Single());
        Pair(lagging, collected);
        Equal((collected, lagging), changes.Last());
        Equal(false, hostWrites);
        var observations = new List<string>();
        var readOnly = Task.Run(() => receiver.Exchange(guest, false, FRAME, lagging, null, observations.Add));
        sender.Exchange(host, true, FRAME, collected, null, _ => { });
        readOnly.GetAwaiter().GetResult();
        Equal(true, observations.Single().Contains(GUEST, StringComparison.Ordinal));
    }

    private static void _Resume(Stream early, Stream late)
    {
        const int paused = 5, release = 6, next = 7, again = 8, done = 9;
        var a = new LanResume();
        var b = new LanResume();
        var peer = Task.Run(() =>
        {
            Equal(paused, b.Tick(paused, true, false, late, _ => { }));
            Equal(null, b.Tick(release, true, true, late, _ => { }));
            Equal(release, b.Tick(next, false, true, late, _ => { }));
            Equal(next, b.Tick(again, true, false, late, _ => { }));
            Equal(again, b.Tick(done, false, true, late, _ => { }));
        });
        Equal(paused, a.Tick(paused, true, false, early, _ => { }));
        Equal(release, a.Tick(release, false, true, early, _ => { }));
        Equal(next, a.Tick(next, true, false, early, _ => { }));
        Equal(again, a.Tick(again, false, true, early, _ => { }));
        peer.GetAwaiter().GetResult();
    }

    private static void _Anchored(Stream early, Stream late)
    {
        const int after = FRAME + 1, next = after + 1, moving = 1, frozen = 0;
        static void Run(Stream stream, PadStep marker, int extra)
        {
            var probe = new LanResume();
            Equal(FRAME, probe.Tick(FRAME, true, false, stream, _ => { }));
            Equal(null, probe.Prepare(marker).Until);
            Enumerable.Range(after, extra).ToList().ForEach(swap =>
                Equal(null, probe.WaitForStep(swap, frozen, true, stream, _ => { })));
            Equal(after, probe.WaitForStep(after + extra, moving, true, stream, _ => { }));
            Equal(false, probe.Waiting);
            Equal(next, probe.Tick(next + extra, false, true, stream, _ => { }));
        }

        var peer = Task.Run(() => Run(late, MARKER, LanResume.MAX_EXTRA));
        Run(early, MARKER, frozen);
        peer.GetAwaiter().GetResult();
    }

    internal static void ResumeGuards()
    {
        const byte local = 0, paused = 1, running = 2, bad = 255;
        const int next = FRAME + 1, second = next + 1;
        static MemoryStream Peer(byte signal) => new([local, paused, local, signal]);
        static LanResume Arm(Stream stream)
        {
            var probe = new LanResume();
            Equal(FRAME, probe.Tick(FRAME, true, true, stream, _ => { }));
            return probe;
        }

        const int frozen = 0, advancing = 1, multiple = 2;
        using var mismatch = Peer(running);
        var anchor = Arm(mismatch);
        Throws<InvalidDataException>(() => new LanResume().Prepare(MARKER));
        Throws<InvalidDataException>(() => anchor.Prepare(MARKER with { Frames = multiple }));
        anchor.Prepare(MARKER);
        Throws<InvalidDataException>(() => anchor.WaitForStep(next, frozen, false, mismatch, _ => { }));
        Throws<InvalidDataException>(() => anchor.WaitForStep(next, multiple, true, mismatch, _ => { }));
        Throws<InvalidDataException>(() => anchor.WaitForStep(next, advancing, true, mismatch, _ => { }));

        using var held = Peer(running);
        Throws<InvalidDataException>(() => Arm(held).Tick(next, true, false, held, _ => { }));
        using var invalid = Peer(bad);
        Throws<InvalidDataException>(() => Arm(invalid).Tick(next, true, true, invalid, _ => { }));
        using var disconnected = Peer(paused);
        Throws<InvalidDataException>(() => Arm(disconnected).Tick(next, false, true, disconnected, _ => { }));
        using var lost = Peer(running);
        var late = Arm(lost);
        Equal(null, late.Tick(next, true, true, lost, _ => { }));
        Throws<InvalidDataException>(() => late.Tick(second, null, true, lost, _ => { }));
        using var unsafeStep = Peer(running);
        var changed = Arm(unsafeStep);
        Equal(null, changed.Tick(next, true, true, unsafeStep, _ => { }));
        Throws<InvalidDataException>(() => changed.Tick(second, false, false, unsafeStep, _ => { }));
        using var stalled = Peer(running);
        var bounded = Arm(stalled);
        Enumerable.Range(next, LanResume.MAX_EXTRA).ToList()
            .ForEach(swap => Equal(null, bounded.Tick(swap, true, true, stalled, _ => { })));

        Throws<InvalidDataException>(() => bounded.Tick(next + LanResume.MAX_EXTRA, true, true, stalled, _ => { }));
    }

    private static void _Arrival(Stream early, Stream late)
    {
        const int start = 1, seen = 2, loading = 3, ready = 4, following = 5;
        var a = new LanArrival();
        var b = new LanArrival();
        var deadline = early.ReadTimeout;
        var peer = Task.Run(() =>
        {
            Equal(start, b.Tick(start, false, late, _ => { }));
            Equal(null, b.Tick(seen, false, late, _ => { }));
            Equal(null, b.Tick(loading, false, late, _ => { }));
            Equal(seen, b.Tick(ready, true, late, _ => { }));
            Equal(loading, b.Tick(following, true, late, _ => { }));
        });
        Equal(start, a.Tick(start, false, early, _ => { }));
        Equal(seen, a.Tick(seen, true, early, _ => { }));
        Equal(loading, a.Tick(loading, true, early, _ => { }));
        peer.GetAwaiter().GetResult();
        Equal(deadline, early.ReadTimeout);
    }

    internal static void RingStat()
    {
        const uint rootPage = 0x10660000, root = 0x10668D98, page = 0x10000, manager = 0x12060000;
        const uint entry = manager + 0x100, cache = manager + 32, key = 0x10F00001, type = 0x200000;
        const uint start = 4, end = 8, stride = 24, value = 12, initial = 21, target = 24, other = 17, missing = 0;
        M.Initialize();
        M.Map(rootPage, page);
        M.Map(manager, page);
        M.W32(root, manager);
        M.W32(manager + start, entry);
        M.W32(manager + end, entry + stride);
        M.W32(entry, key);
        M.W32(entry + start, type);
        M.W32(entry + value, initial);
        M.W32(cache, key);
        M.W32(cache + start, type);
        M.W32(cache + value, initial);
        var prior = LanRingStat.Read()!.Value;
        prior.Apply(initial, target);
        Equal(target, M.R32(entry + value));
        Equal(target, M.R32(cache + value));
        Throws<InvalidDataException>(() => prior.Apply(initial, other));
        M.W32(cache, other);
        var updated = LanRingStat.Read()!.Value;
        Throws<InvalidDataException>(() => updated.Apply(target, uint.MaxValue));
        updated.Apply(target, initial);
        Equal(target, M.R32(cache + value));
        M.W32(manager + end, entry + value);
        Equal(null, LanRingStat.Read());
        M.W32(root, missing);
        Equal(null, LanRingStat.Read());
    }

    internal static void Clock()
    {
        const uint timer = 0x12310000, page = 0x10000, constants = 0x101E0000, unit = constants + 0x4980;
        const uint frameTime = 0x02C95D4C, world = 0x02BC8584, magnet = 0x0349C8D8, system = 0x02C77F68;
        const uint enabled = 0x60, paused = 0x228, frame = 0x50, real = 0x54, ui = 8;
        const uint flags = 3, missing = 0, elapsed = 8, uiElapsed = 10;
        const byte yes = 1;
        const float scale = 0.5f, delta = 0.125f, step = 0.0625f;
        const string expected = "[clock-v1] 43 4 5 0.125 0.5 1 0 0 0 w3=0.0625,w3=0.0625,m=0.125";
        const string frozen = "[clock-v1] 44 4 5 0 0.5 0 0 0 0 -";
        const int next = FRAME + 1, last = next + 1;
        var clock = new LanClock();
        M.Initialize();
        M.Map(constants, page);
        M.Map(timer, page);
        M.WF32(unit, scale);
        M.W64(timer, elapsed);
        M.W64(timer + ui, uiElapsed);
        M.WF32(timer + frame, delta);
        M.WF32(timer + real, scale);
        M.W8(timer + enabled, yes);
        clock.Observe(frameTime, uint.MaxValue, flags, delta);
        Equal(null, clock.Sample(FRAME));
        clock.Observe(frameTime, timer, flags, delta);
        clock.Observe(world, missing, flags, step);
        Equal(null, clock.Sample(FRAME));
        clock.Observe(system, missing, flags, delta);
        clock.Observe(world, missing, flags, step);
        clock.Observe(world, missing, flags, step);
        clock.Observe(magnet, missing, flags, delta);
        const int advancing = 2;
        Equal(advancing, clock.Advancing);
        Equal(expected, clock.Sample(next));
        Equal(AUTOMATIC, clock.Advancing);
        Equal(false, clock.Paused);
        M.W8(timer + paused, yes);
        Equal(false, clock.Paused);
        Equal(frozen, clock.Sample(last));
        clock.Observe(world, missing, flags, missing);
        clock.Observe(world, missing, flags, double.NaN);
        Equal(AUTOMATIC, clock.Advancing);
        clock.Observe(system, missing, flags, delta);
        Equal(true, clock.Paused);
        _MenuTimer(timer, frameTime, system, paused);
        const uint fixedOffset = 0x204, changed = 42;
        Equal(null, clock.Begin(system));
        var experiment = new LanClock(true);
        experiment.Observe(frameTime, timer, flags, delta);
        Equal(null, experiment.Begin(system));
        Equal(null, experiment.Sample(FRAME));
        Equal(null, experiment.Begin(world));
        using (experiment.Begin(system)!.Value)
        {
            Equal(true, M.R32(timer + fixedOffset) != missing);
            Equal(null, experiment.Begin(system));
        }

        Equal(missing, M.R32(timer + fixedOffset));
        using (experiment.Begin(system)!.Value) M.W32(timer + fixedOffset, changed);
        Equal(changed, M.R32(timer + fixedOffset));
        Equal(null, experiment.Begin(system));
        Equal(null, clock.Sample(AUTOMATIC));
        Equal(null, clock.Paused);
        Equal(null, clock.Sample(FRAME));
    }

    internal static void Pickups()
    {
        const uint page = 0x10000, table = 0x11470000, tags = 0x102B0000, tag = 0x102B2CC0, pooled = 0x102B3E50;
        const uint owner = 0x12300000, message = owner + 0x200, entity = owner + 0x400, label = owner + 0x800;
        const uint eventType = 16, text = 4, collector = 8, id = 17, kind = 0x6C, ring = 1, other = 2;
        const uint pointer = 8, x = 0x5C, y = 0x6C, z = 0x7C, ground = 0x1534, taken = 0x51;
        const byte yes = 1, no = 0;
        const uint name = 0x41420000, missing = 0;
        const float east = 1.25f, north = -2f, altitude = 3;
        const string pose = "17:1.25,-2,3:1", placed = "placed 17:1.25,-2,3 17 0 0 1", dynamicRing = "spawned";
        var trace = new List<string>();
        var probe = new LanPickups(trace.Add);
        M.Initialize();
        M.Map(table, page);
        M.Map(tags, page);
        M.Map(owner, page);
        M.W32(StoryCoop.ROSTER, owner);
        M.W32(owner + pointer, entity);
        M.W8(owner + ground, yes);
        M.W32(entity + pointer, id);
        M.WF32(entity + x, east);
        M.WF32(entity + y, north);
        M.WF32(entity + z, altitude);
        M.W32(tag, name);
        M.W32(pooled, name);
        M.W32(label, name);
        M.W32(message, eventType);
        M.W32(message + text, label);
        M.W32(message + collector, id);
        M.W8(owner + taken, no);
        Equal(null, probe.Observe(LanPickups.PLACED, owner, message));
        probe.Sample(FRAME);
        Equal(true, trace.Single().Contains(pose, StringComparison.Ordinal));
        Equal(null, probe.Observe(LanPickups.PLACED, uint.MaxValue, message));
        Equal(null, probe.Observe(LanPickups.PLACED, owner, uint.MaxValue));
        var hit = probe.Observe(LanPickups.PLACED, owner, message)!.Value;
        M.W8(owner + taken, yes);
        probe.Complete(hit);
        Equal(true, trace.Last().Contains(placed, StringComparison.Ordinal));
        M.W32(owner + kind, other);
        Equal(null, probe.Observe(LanPickups.SPAWNED, owner, message));
        M.W32(owner + kind, ring);
        probe.Complete(probe.Observe(LanPickups.SPAWNED, owner, message)!.Value);
        Equal(true, trace.Last().Contains(dynamicRing, StringComparison.Ordinal));
        M.W32(label, other);
        Equal(null, probe.Observe(LanPickups.PLACED, owner, message));
        M.W32(StoryCoop.ROSTER, missing);
        const uint state = 0x1B48, speed = 0x161C;
        const string companion = "17:1.25,-2,3:1 2 1.25", absent = "-";
        M.W32(StoryCoop.TAILS, owner);
        M.W32(owner + state, other);
        M.WF32(owner + speed, east);
        Equal(companion, LanPickups.Companion(StoryCoop.TAILS));
        Equal(absent, LanPickups.Companion(StoryCoop.ROSTER));
        M.W32(StoryCoop.TAILS, missing);
        Equal(absent, LanPickups.Companion(StoryCoop.TAILS));
        M.W32(StoryCoop.ROSTER, owner);
        Equal(companion, LanPickups.Companion(StoryCoop.ROSTER));
    }

    internal static void Frames()
    {
        var frame = new LanFrame(FRAME, SAMPLE, P1);
        var packet = frame.Encode();
        Equal(frame, LanFrame.Decode(packet, FRAME));
        Throws<InvalidDataException>(() => LanFrame.Decode(packet, FRAME + 1));
        Throws<InvalidDataException>(() => LanFrame.Decode(packet.AsSpan(TRUNCATE), FRAME));
        var active = frame with { Sample = SAMPLE with { Coop = true, Heroes = HASH } };
        Equal(active, LanFrame.Decode(active.Encode(), FRAME));
        var end = frame with { Pad = null };
        Equal(end, LanFrame.Decode(end.Encode(), FRAME));
        using var truncated = new MemoryStream();
        Throws<EndOfStreamException>(() => LanFrame.Exchange(truncated, true, frame, _ => { }));
    }
}
