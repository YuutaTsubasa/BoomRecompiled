using Boom.Formats.Wiiu;
using Boom.Wiiu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static partial class LanProbeTests
{
    private const uint NO_BUTTONS = 0;

    internal static void MenuSymbols()
    {
        const string advance = "Advance__12CFlashPlayerFf", update = "Update__15CFlashUIElementFf";
        const uint advanceSize = 0x1E4, updateSize = 0x50, instruction = 4;
        const byte info = 0;
        var player = new RplSymbol(advance, LanClock.ADVANCE_UI, advanceSize, info, AUTOMATIC);
        var element = new RplSymbol(update, LanClock.UPDATE_UI, updateSize, info, AUTOMATIC);
        Equal(true, LanClock.SupportsPause([player, element]));
        Equal(false, LanClock.SupportsPause([element]));
        Equal(false, LanClock.SupportsPause([player, element with { Value = element.Value + instruction }]));
        Equal(false, LanClock.SupportsPause([player with { Size = advanceSize - instruction }, element]));
        Equal(false, LanClock.SupportsPause([player, element with { Name = advance }]));
    }

    private static void _MenuTimer(uint timer, uint frameTime, uint system, uint paused)
    {
        const double elapsed = 0.029, idle = 0;
        const float step = 1f / 30f;
        const byte running = 0, stopped = 1;
        const uint call = LanClock.ADVANCE_RETURN, noFlags = 0;
        var live = new LanClock(fixedStep: true, syncPause: true);
        var serial = new LanClock(fixedStep: true);
        Equal(elapsed, live.MenuDelta(call, elapsed));
        void Update(LanClock clock)
        {
            clock.Observe(frameTime, timer, noFlags, elapsed);
            clock.Sample(FRAME);
            clock.Observe(system, timer, noFlags, elapsed);
        }

        Update(live);
        Update(serial);
        Equal((double)step, live.MenuDelta(call, elapsed));
        Equal(elapsed, serial.MenuDelta(call, elapsed));
        Equal(elapsed, live.MenuDelta(LanClock.UPDATE_UI, elapsed));
        Equal(idle, live.MenuDelta(call, idle));
        Equal(-elapsed, live.MenuDelta(call, -elapsed));
        Equal(double.PositiveInfinity, live.MenuDelta(call, double.PositiveInfinity));
        M.W8(timer + paused, running);
        Update(live);
        Equal(elapsed, live.MenuDelta(call, elapsed));
        M.W8(timer + paused, stopped);
    }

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

    internal static void HeldDirection()
    {
        const int frozen = 0, first = 1, multiple = 2;
        var stick = P1 with { Buttons = NO_BUTTONS };
        var arrow = default(RemotePad) with { Buttons = VpadButtons.LEFT };
        var both = (stick, arrow);
        Equal(true, LanResume.CanHold(both, true, frozen));
        Equal(true, LanResume.CanHold(both, false, first));
        Equal(true, LanResume.CanHold((default, stick), false, first));
        Equal(true, LanResume.CanHold((arrow, default), true, frozen));
        Equal(false, LanResume.CanHold((stick, P2 with { Buttons = NO_BUTTONS }), true, frozen));
        Equal(false, LanResume.CanHold((P1, arrow), true, frozen));
        Equal(false, LanResume.CanHold((stick, arrow with { Buttons = VpadButtons.PLUS }), false, first));
        Equal(false, LanResume.CanHold(both, null, frozen));
        Equal(false, LanResume.CanHold(both, true, first));
        Equal(false, LanResume.CanHold(both, false, frozen));
        Equal(false, LanResume.CanHold(both, false, multiple));
    }

    private static void _HeldResume(Stream early, Stream late)
    {
        const int frozen = 0, moving = 1, extra = 3, resume = FRAME + 1, next = resume + 1;
        static void Run(Stream stream, bool host, int delay)
        {
            var probe = new LanResume();
            var direction = host ? P1 with { Buttons = NO_BUTTONS } : default(RemotePad) with { Buttons = VpadButtons.RIGHT };
            Equal(FRAME, probe.Tick(FRAME, true, false, stream, _ => { }));
            var pair = LanFrame.Exchange(stream, host, new(FRAME, SAMPLE, direction, Live: true), _ => { })!.Value;
            Enumerable.Range(resume, delay).ToList().ForEach(swap =>
                Equal(null, probe.Tick(swap, true, LanResume.CanHold(pair, true, frozen), stream, _ => { })));
            Equal(resume, probe.Tick(resume + delay, false, LanResume.CanHold(pair, false, moving), stream, _ => { }));
            var released = new LanFrame(resume, SAMPLE, default(RemotePad), Live: true);
            Equal(default((RemotePad, RemotePad)), LanFrame.Exchange(stream, host, released, _ => { })!.Value);
            Equal(next, probe.Tick(next + delay, false, true, stream, _ => { }));
        }

        var peer = Task.Run(() => Run(late, false, extra));
        Run(early, true, frozen);
        peer.GetAwaiter().GetResult();
    }

    private static void _Live(Stream host, Stream guest)
    {
        _HeldResume(host, guest);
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
