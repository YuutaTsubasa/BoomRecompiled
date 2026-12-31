using Boom.Wiiu.Gpu;

namespace Boom.Tests;

internal static partial class ShaderTests
{
    internal static void Gx2LinearUpload()
    {
        const uint textureOnly = 1, colorTexture = 3, linear = 0, aligned = 1, linearSpecial = 16;
        const uint micro = 2, macro = 4, bankSwapped = 11;

        Check.Equal(true, Tiling.ReplacesTiledWriter(linearSpecial, textureOnly, macro));
        Check.Equal(true, Tiling.ReplacesTiledWriter(linearSpecial, textureOnly, micro));
        Check.Equal(true, Tiling.ReplacesTiledWriter(linearSpecial, textureOnly, bankSwapped));
        Check.Equal(false, Tiling.ReplacesTiledWriter(linearSpecial, textureOnly, linearSpecial));
        Check.Equal(false, Tiling.ReplacesTiledWriter(linearSpecial, textureOnly, linear));
        Check.Equal(false, Tiling.ReplacesTiledWriter(linearSpecial, textureOnly, aligned));
        Check.Equal(false, Tiling.ReplacesTiledWriter(linearSpecial, colorTexture, macro));
        Check.Equal(false, Tiling.ReplacesTiledWriter(macro, textureOnly, macro));
        Check.Equal(false, Tiling.ReplacesTiledWriter(aligned, textureOnly, macro));
    }

    internal static void Gx2LinearDepthReuse()
    {
        const uint address = 4096, original = 8192, edge = 1024, layer = 1, format = 0x80E, texture = 0x0DE1;
        const int single = 1;
        var depth = new SurfaceKey(original, edge, edge, layer, format, texture, true, single);
        var writers = new SurfaceWriters<object>();
        var source = new object();
        var stale = new object();
        writers.Publish(depth, source);
        writers.Publish(depth with { Address = address }, stale);
        writers.Alias(address, edge, edge, source);
        Check.Equal(source, writers.FindAlias(address, edge, edge));
        Check.Equal(stale, writers.Forget(address, edge, edge));
        Check.Equal(null, writers.FindAlias(address, edge, edge));
        Check.Equal(null, writers.Find(address, edge, edge));
        Check.Equal(source, writers.Find(original, edge, edge));
        writers.Alias(address, edge, edge, source);
        Check.Equal(null, writers.Forget(address, edge, edge));
        Check.Equal(null, writers.FindAlias(address, edge, edge));
        Check.Equal(source, writers.Find(original, edge, edge));
    }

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
