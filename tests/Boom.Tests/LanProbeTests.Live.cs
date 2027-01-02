using Boom.Wiiu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static partial class LanProbeTests
{
    internal static void LiveInput()
    {
        const string segment = "60 @live";
        var input = new LanLive();
        var step = PadStep.Parse(segment, _ => VpadButtons.A);
        input.Poll(P1, FRAME);
        Equal(step with { Until = null }, input.Prepare(step));
        Equal(default(RemotePad), input.Take(FRAME));
        input.Poll(P1, FRAME);
        input.Poll(default(RemotePad), FRAME);
        Equal(default(RemotePad) with { Buttons = VpadButtons.A }, input.Take(FRAME));
        Equal(default(RemotePad), input.Take(FRAME));
        input.Poll(P2, FRAME);
        Equal(P2, input.Take(FRAME));
        input.Poll(P2, FRAME);
        Equal(P2, input.Take(FRAME));
        input.Poll(default(RemotePad), FRAME);
        Equal(default(RemotePad), input.Take(FRAME));
        input.Poll(P1, FRAME);
        input.Poll(null, FRAME);
        Equal(default(RemotePad), input.Take(FRAME));
        input.Poll(P1, FRAME);
        Equal(default(RemotePad), input.Take(FRAME + LanLive.MAX_AGE_MS));
        input.Poll(P1, FRAME);
        Equal(MARKER, input.Prepare(MARKER));
        Equal(default(RemotePad), input.Take(FRAME));

        input.Prepare(step);
        input.Poll(P2, FRAME);
        input.Poll(default(RemotePad), FRAME + LanLive.MAX_AGE_MS);
        Equal(default(RemotePad), input.Take(FRAME + LanLive.MAX_AGE_MS));
    }

    private static void _Live(Stream host, Stream guest)
    {
        var first = new LanFrame(FRAME, SAMPLE, P1, Live: true);
        var second = first with { Pad = P2 };
        var other = Task.Run(() => LanFrame.Exchange(guest, false, second, _ => { }));
        Equal((P1, P2), LanFrame.Exchange(host, true, first, _ => { })!.Value);
        Equal((P1, P2), other.GetAwaiter().GetResult()!.Value);
        var mismatch = Task.Run(() => Throws<InvalidDataException>(
            () => LanFrame.Exchange(guest, false, second with { Live = false }, _ => { })));
        Throws<InvalidDataException>(() => LanFrame.Exchange(host, true, first, _ => { }));
        mismatch.GetAwaiter().GetResult();
    }
}
