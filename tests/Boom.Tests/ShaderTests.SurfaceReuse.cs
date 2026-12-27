using Boom.Wiiu.Gpu;

namespace Boom.Tests;

internal static partial class ShaderTests
{
    internal static void Gx2SurfaceReuse()
    {
        const uint address = 4096, edge = 128, shortSide = 64, layer = 1, faces = 6, linear = 0x31, srgb = 0x431;
        const uint texture = 0x0DE1, cube = 0x8513, array = 0x8C1A;
        const int single = 1, chain = 4;
        var first = new SurfaceKey(address, edge, edge, layer, linear, texture, false, single);
        var second = first with { Format = srgb };
        var reflection = first with { Layers = faces, Target = cube };
        Check.Equal(false, first == second);
        Check.Equal(false, reflection == (reflection with { Target = array }));
        Check.Equal(false, reflection == (reflection with { Levels = chain }));

        var writers = new SurfaceWriters<object>();
        var a = new object();
        var b = new object();
        Check.Equal(null, writers.Publish(first, a));
        Check.Equal(a, writers.Publish(second, b));
        Check.Equal(b, writers.Find(address, edge, edge));
        Check.Equal(null, writers.Find(address, edge, shortSide));
        Check.Equal(null, writers.Publish(second, b));
        Check.Equal(b, writers.Publish(first, a));
        Check.Equal(a, writers.Find(address, edge, edge));
        Check.Equal(a, writers.Forget(address, edge, edge));
        Check.Equal(null, writers.Find(address, edge, edge));
    }
}
