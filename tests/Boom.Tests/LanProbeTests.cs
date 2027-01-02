using System.Net;
using Boom.Ctr;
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
