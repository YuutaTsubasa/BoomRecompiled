using Boom.Wiiu.Gpu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static partial class ShaderTests
{
    private const int DISPATCH_PAIRS = 2048, DRAW_WORKERS = 4;

    internal static void Gx2DrawOrder()
    {
        var renderer = new DrawDispatch(action => action());
        var events = new List<string>();
        const string draw = "draw", clear = "clear", present = "present", invalidate = "invalidate";
        void Draw() => events.Add(draw);

        void Invalidate() => events.Add(invalidate);

        Equal(true, renderer.TryExecute(Invalidate));
        Equal(true, renderer.TryExecute(Draw));
        renderer.Queued();
        renderer.Queued();
        Equal(false, renderer.TryExecute(Draw));
        renderer.Dispatch(() => events.Add(clear));
        Equal(false, renderer.TryExecute(Invalidate));
        Equal(false, renderer.TryExecute(Draw));
        renderer.Dispatch(() => events.Add(present));
        renderer.Queued();
        Throws<InvalidOperationException>(() => renderer.Dispatch(() => events.Single()));
        Equal(true, renderer.TryExecute(Draw));
        renderer.Stop();
        Equal(false, renderer.TryExecute(Draw));
        Equal(true, events.SequenceEqual([invalidate, draw, clear, present, draw]));
    }

    internal static void Gx2DrawExclusion()
    {
        var renderer = new DrawDispatch(action => action());
        const int initial = 0;
        var count = initial;
        void Record() => count++;

        Enumerable.Range(0, DISPATCH_PAIRS).AsParallel().WithDegreeOfParallelism(DRAW_WORKERS).ForAll(_ =>
        {
            Equal(true, renderer.TryExecute(Record));
            renderer.Tick(Record);
        });

        Equal(DISPATCH_PAIRS + DISPATCH_PAIRS, count);
    }
}
