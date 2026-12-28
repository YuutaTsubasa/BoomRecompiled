using Boom.Launcher;
using Boom.Ctr;
using static Boom.Tests.Check;
using Notice = Boom.Launcher.MenuPipe.Notice;

namespace Boom.Tests;

internal static class LinkExchangeTests
{
    private const int START = 0, SEARCH = 1000, SENT = 2000, TIMEOUT = 30000, DONE = 8000;
    private const int WIDTH = 800, HEIGHT = 960, CENTER = 200, MIDDLE = 360, SCALE = 2;
    private const int FIRST = 0, LAST = 1;
    internal static void Pair()
    {
        Array.ForEach(new[] { true, false }, first =>
            Array.ForEach(new[] { Notice.LinkTier0, Notice.LinkTier1, Notice.LinkTier2, Notice.LinkTier3 },
                tier => _RoundTrip(first, tier)));
        var cancelled = new LinkExchange(true, _ => false, _ => false);
        cancelled.Receive(true, Notice.LinkLyric, START);
        Equal(false, cancelled.Finished(TIMEOUT));
        cancelled.Receive(true, Notice.LinkAbort, TIMEOUT);
        Equal(true, cancelled.Finished(TIMEOUT));
        Equal(false, cancelled.Success);

        var back = new LinkExchange(false, _ => false, _ => false);
        back.Receive(true, Notice.LinkTier3, START);
        back.Receive(false, Notice.LinkBack, SEARCH);
        Equal(true, back.Cancelled);
        Equal(true, back.Finished(SEARCH));
        Equal(false, back.Success);

        var lost = new LinkExchange(false, _ => true, _ => true);
        lost.Receive(true, Notice.LinkTier0, START);
        lost.Receive(false, Notice.LinkLyric, START);
        Equal(false, lost.Finished(SENT));
        Equal(true, lost.Finished(TIMEOUT));
        Equal(false, lost.Success);

        Array.ForEach(Enum.GetValues<Notice>().Where(MenuPipe.LinkSignal).ToArray(), signal =>
        {
            Equal(false, MenuPipe.TryRequest(signal, out _));
            Equal<int?>(null, MenuPipe.ReadRate(signal));
            Equal(false, MenuPipe.TryLayout(signal, out _));
        });
    }

    private static void _RoundTrip(bool lyricFirst, Notice tier)
    {
        var output = new List<(bool, Notice)>();
        bool Record(bool primary, Notice signal)
        {
            output.Add((primary, signal));
            return true;
        }

        var pair = new LinkExchange(lyricFirst, signal => Record(true, signal), signal => Record(false, signal));
        pair.Receive(true, lyricFirst ? Notice.LinkLyric : tier, START);
        Equal(false, pair.Finished(TIMEOUT));
        pair.Receive(false, lyricFirst ? tier : Notice.LinkLyric, TIMEOUT);
        Equal(false, pair.Finished(TIMEOUT + SEARCH));
        Equal(FIRST, output.Count);
        Equal(false, pair.Finished(TIMEOUT + SENT));
        Equal((lyricFirst, tier), output[FIRST]);
        pair.Receive(lyricFirst, Notice.LinkAccepted, TIMEOUT + SENT);
        Equal((!lyricFirst, Notice.LinkAccepted), output[LAST]);
        Equal(false, pair.Success);
        pair.Receive(!lyricFirst, Notice.LinkAccepted, TIMEOUT + SENT);
        Equal(true, pair.Success);
        Equal(false, pair.Finished(TIMEOUT + SENT));
        Equal(true, pair.Finished(TIMEOUT + DONE));
    }

    internal static void Stacked()
    {
        var previous = ScreenComposition.Current;
        try
        {
            ScreenComposition.Linked = true;
            var layers = ScreenComposition.Current;
            Equal(((float)FIRST, (float)FIRST, (float)SCALE), ScreenComposition.Fit(WIDTH, HEIGHT, layers));
            Equal(false, ScreenComposition.Map(CENTER, FIRST, out _, out _));
            Equal(true, ScreenComposition.Map(CENTER, MIDDLE, out var x, out var y));
            Equal((ushort)(layers[LAST].Source.W / SCALE), x);
            Equal((ushort)(layers[LAST].Source.H / SCALE), y);
        }
        finally { ScreenComposition.Linked = false; }

        Equal(previous, ScreenComposition.Current);
    }
}
