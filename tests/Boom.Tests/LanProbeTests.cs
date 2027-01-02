using System.Net;
using BotNetwork = Boom.Ctr.BotNetwork;
using Boom.Wiiu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class LanProbeTests
{
    private const int TIMEOUT_MS = 5000, FRAME = 42, DIGEST_LENGTH = 64, AUTOMATIC = 0;
    private const string PREFIX = "boom-lc-probe-v1", ONE_SAMPLE = "heroes=one-sided";
    private const int TRUNCATE = 1;
    private static readonly string HASH = new('A', DIGEST_LENGTH);
    private static readonly LanSample SAMPLE = new(FRAME, HASH, null);
    private static readonly RemotePad P1 = new(VpadButtons.A, 1, -1, 0, 0);
    private static readonly RemotePad P2 = new(VpadButtons.B, 0, 0, -1, 1);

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
        _Rings(host, guest);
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
