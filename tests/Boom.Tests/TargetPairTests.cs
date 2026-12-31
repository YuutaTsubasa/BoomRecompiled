using static Boom.Ctr.Gpu.Surfaces;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class TargetPairTests
{
    private const uint FIRST = 0x1000, SECOND = 0x2000;
    private const int SCALED = 3, NATIVE = 1, PIXEL_BYTES = sizeof(uint);

    internal static void RestoresStorage()
    {
        _CheckAlternation(false, Target.RGBA);
        _CheckAlternation(true, Target.DEPTH_STENCIL);
    }

    private static void _CheckAlternation(bool depth, uint format)
    {
        var released = new List<Surface>();
        var pair = new TargetPair(released.Add);
        var small = new Target(FIRST, Target.OFFSCREEN_WIDTH, Target.HALF_HEIGHT, format, depth, SCALED);
        var large = small with { Height = Target.FULL_HEIGHT };
        var a = _Surface(small);
        var b = _Surface(large);
        Equal(null, pair.Retire(a, large));
        Equal(a, pair.Retire(b, small));
        Equal(true, a.CpuDirty);
        Equal(false, a.GpuDirty);
        Equal(b, pair.Retire(a, large));
        Equal(false, released.Any());
        Equal(null, pair.Retire(b, small with { Scale = NATIVE }));
        Equal(true, released.SequenceEqual([a, b]));
    }

    internal static void RejectsIncompatibleTargets()
    {
        var released = new List<Surface>();
        var pair = new TargetPair(released.Add);
        var small = new Target(FIRST, Target.OFFSCREEN_WIDTH, Target.HALF_HEIGHT, Target.RGBA, false, NATIVE);
        var large = small with { Height = Target.FULL_HEIGHT };
        var a = _Surface(small);
        Equal(false, small.AlternatesWith(a));
        Equal(false, (large with { Address = SECOND }).AlternatesWith(a));
        Equal(false, (large with { Width = Target.HALF_HEIGHT }).AlternatesWith(a));
        Equal(false, (large with { Format = Target.DEPTH_STENCIL }).AlternatesWith(a));
        Equal(false, (large with { Depth = true }).AlternatesWith(a));
        Equal(null, pair.Retire(a, large));
        var other = _Surface(large with { Address = SECOND });
        Equal(null, pair.Retire(other, small with { Address = SECOND }));
        Equal(true, released.SequenceEqual([a]));
        Equal(null, pair.Retire(_Surface(small), default));
        Equal(other, pair.Retire(_Surface(small with { Address = SECOND }), large with { Address = SECOND }));
    }

    private static Surface _Surface(Target target) => new()
    {
        Address = target.Address, Width = target.Width, Height = target.Height, Format = target.Format,
        Depth = target.Depth, Scale = target.Scale, CpuDirty = false, GpuDirty = true,
        Tex = FIRST, Native = FIRST, NativeFbo = SECOND, LargeFbo = SECOND, Bpp = PIXEL_BYTES
    };
}
