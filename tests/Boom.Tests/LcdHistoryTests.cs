using Boom.Ctr;
using static Boom.Tests.Check;
using static Boom.Ctr.LcdHistory;

namespace Boom.Tests;

internal static class LcdHistoryTests
{
    private const uint TOP = 0x1F000000, TOUCH = 0x1F046500;
    private const int WIDE = 400, NARROW = 320, START = 0, SECOND = 1;
    private const long FIRST_TICK = 9, NEXT_TICK = 10;
    private const byte INITIAL = 12, UPDATED = 74;
    private static readonly byte[] OUTPUT = [INITIAL, UPDATED, INITIAL];

    internal static void TransferLifetime()
    {
        var history = new LcdHistory();
        var first = history.Begin(TOP, LcdTransfer.CRYSTAL, WIDE, OUTPUT.Length);
        first.Pixels[START] = INITIAL;
        Equal(NONE, history.BeforeRead(TOP));
        Equal(Status.Writing, history.AfterRead(TOP, NONE, WIDE, LcdTransfer.BGR8, OUTPUT, out _));
        var packed = (byte[])OUTPUT.Clone();
        history.Complete(TOP, first.Ticket, packed, FIRST_TICK);
        packed[SECOND] = INITIAL;
        var ticket = history.BeforeRead(TOP);
        Equal(first.Ticket, ticket);
        Equal(Status.Changed, history.AfterRead(TOP, ticket, WIDE, LcdTransfer.BGR8, packed, out var rejected));
        Equal(true, rejected == null);
        Equal(Status.Matched, history.AfterRead(TOP, ticket, WIDE, LcdTransfer.BGR8, OUTPUT, out var frame));
        var next = history.Begin(TOP, LcdTransfer.CRYSTAL, WIDE, OUTPUT.Length);
        next.Pixels[START] = UPDATED;
        history.Complete(TOP, next.Ticket, OUTPUT, NEXT_TICK);
        Equal(INITIAL, frame!.Value.Pixels[START]);
        Equal(FIRST_TICK, frame.Value.Frame);
        Equal(Status.Replaced, history.AfterRead(TOP, ticket, WIDE, LcdTransfer.BGR8, OUTPUT, out _));
    }

    internal static void LatchTiming()
    {
        var history = new LcdHistory();
        var older = history.Begin(TOP, LcdTransfer.FIRE, WIDE, OUTPUT.Length);
        var newer = history.Begin(TOP, LcdTransfer.FIRE, WIDE, OUTPUT.Length);
        Equal(false, ReferenceEquals(older.Pixels, newer.Pixels));
        history.Complete(TOP, older.Ticket, OUTPUT, FIRST_TICK);
        var duringWrite = history.BeforeRead(TOP);
        Equal(NONE, duringWrite);
        history.Complete(TOP, newer.Ticket, OUTPUT, NEXT_TICK);
        Equal(Status.Replaced, history.AfterRead(TOP, duringWrite, WIDE, LcdTransfer.RGB565, OUTPUT, out _));
        Equal(newer.Ticket, history.BeforeRead(TOP));
        history.Invalidate(TOP);
        Equal(Status.Missing, history.AfterRead(TOP, newer.Ticket, WIDE, LcdTransfer.RGB565, OUTPUT, out _));
    }

    internal static void IndependentScreens()
    {
        var history = new LcdHistory();
        var touch = history.Begin(TOUCH, LcdTransfer.FIRE, NARROW, OUTPUT.Length);
        history.Complete(TOUCH, touch.Ticket, OUTPUT, FIRST_TICK);
        var top = history.Begin(TOP, LcdTransfer.FIRE, WIDE, OUTPUT.Length);
        history.Complete(TOP, top.Ticket, OUTPUT, NEXT_TICK);
        Equal(Status.Missing, history.AfterRead(TOUCH, touch.Ticket, WIDE, LcdTransfer.RGB565, OUTPUT, out _));
        Equal(Status.Missing, history.AfterRead(TOUCH, touch.Ticket, NARROW, LcdTransfer.BGR8, OUTPUT, out _));
        Equal(Status.Matched, history.AfterRead(TOUCH, touch.Ticket, NARROW, LcdTransfer.RGB565, OUTPUT, out var bottom));
        Equal(Status.Matched, history.AfterRead(TOP, top.Ticket, WIDE, LcdTransfer.RGB565, OUTPUT, out var upper));
        Equal(FIRST_TICK, bottom!.Value.Frame);
        Equal(NEXT_TICK, upper!.Value.Frame);
    }
}
