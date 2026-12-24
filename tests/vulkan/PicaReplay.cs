using System.Runtime.InteropServices;

namespace Boom.Graphics;

internal readonly record struct ReplayTarget(byte[] Color, uint[] DepthStencil)
{
    internal bool Matches(ReadOnlySpan<byte> color, ReadOnlySpan<uint> depthStencil) =>
        color.SequenceEqual(Color) && depthStencil.SequenceEqual(DepthStencil);
}

internal readonly record struct ReplayLighting(float[] Uniforms, float[] Lookup)
{
    internal void Write(BinaryWriter writer)
    {
        const int vectors = 57, components = 4, tables = 24, entries = 256, channels = 2;
        if (Uniforms.Length != vectors * components || Lookup.Length != tables * entries * channels)
            throw new InvalidDataException(nameof(ReplayLighting));

        writer.Write(MemoryMarshal.AsBytes(Uniforms.AsSpan()));
        writer.Write(MemoryMarshal.AsBytes(Lookup.AsSpan()));
    }
}

internal readonly record struct ReplayTexture(int Unit, int Width, int Height, uint Parameters, uint Border, byte[] Pixels)
{
    internal void Write(BinaryWriter writer)
    {
        writer.Write(Unit);
        writer.Write(Width);
        writer.Write(Height);
        writer.Write(Parameters);
        writer.Write(Border);
        writer.Write(Pixels);
    }
}

internal readonly record struct PicaReplay(int Width, int Height, int TextureWidth, int TextureHeight, uint Topology, int Count, uint Filters)
{
    private const int FIRST = 0, STRIDE = 64;
    internal const string FILE_NAME = "draw.bin";
    private static readonly byte[] MAGIC = "PIC1"u8.ToArray();
    private static readonly byte[] TEXTURES = "PIC2"u8.ToArray();
    private static readonly byte[] LIT = "PIC3"u8.ToArray();

    internal void Save(string directory, float[] vertices, int[]? indices, int min, float[] vs, float[] fs, byte[] texture, byte[] reference)
    {
        using var file = File.Open(Path.Combine(directory, FILE_NAME), FileMode.CreateNew);
        Write(file, vertices, indices, min, vs, fs, texture, reference);
    }

    internal void Write(Stream stream, float[] vertices, int[]? indices, int min, float[] vs, float[] fs, byte[] texture, byte[] reference)
    {
        using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        _WriteGeometry(writer, MAGIC, vertices, indices, min, vs, fs);
        writer.Write(texture);
        writer.Write(reference);
    }

    internal void WriteTextures(Stream stream, float[] vertices, int[]? indices, int min, float[] vs, float[] fs, ReplayTexture[] textures, byte[] reference, ReplayLighting? lighting = null)
    {
        using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        _WriteGeometry(writer, lighting.HasValue ? LIT : TEXTURES, vertices, indices, min, vs, fs, textures.Length);
        Array.ForEach(textures, texture => texture.Write(writer));
        lighting?.Write(writer);
        writer.Write(reference);
    }

    private void _WriteGeometry(BinaryWriter writer, byte[] magic, float[] vertices, int[]? indices, int min, float[] vs, float[] fs, int? units = null)
    {
        const int reserved = 0;
        writer.Write(magic);
        writer.Write(Width);
        writer.Write(Height);
        writer.Write(units ?? TextureWidth);
        writer.Write(units.HasValue ? reserved : TextureHeight);
        writer.Write(Topology);
        writer.Write(Count);
        writer.Write(units.HasValue ? (uint)reserved : Filters);
        Array.ForEach(Enumerable.Range(FIRST, Count).ToArray(), i =>
        {
            var vertex = indices == null ? i : indices[i] - min;
            writer.Write(MemoryMarshal.AsBytes(vertices.AsSpan(vertex * STRIDE, STRIDE)));
        });

        writer.Write(MemoryMarshal.AsBytes(vs.AsSpan()));
        writer.Write(MemoryMarshal.AsBytes(fs.AsSpan()));
    }
}

internal readonly record struct PicaDepth(uint Test, uint Stencil, uint Operations, uint Cull)
{
    private const string FILE_NAME = "depth.bin";
    private static readonly byte[] MAGIC = "PDS1"u8.ToArray();

    internal void Write(BinaryWriter writer)
    {
        writer.Write(Test);
        writer.Write(Stencil);
        writer.Write(Operations);
        writer.Write(Cull);
    }

    internal void SavePair(string directory, PicaDepth next, uint[] seed, uint[] first, uint[] second)
    {
        using var writer = new BinaryWriter(File.Open(Path.Combine(directory, FILE_NAME), FileMode.CreateNew));
        writer.Write(MAGIC);
        Write(writer);
        next.Write(writer);
        writer.Write(MemoryMarshal.AsBytes(seed.AsSpan()));
        writer.Write(MemoryMarshal.AsBytes(first.AsSpan()));
        writer.Write(MemoryMarshal.AsBytes(second.AsSpan()));
    }
}

internal readonly record struct RasterBox(int X, int Y, int Width, int Height)
{
    internal void Write(BinaryWriter writer)
    {
        writer.Write(X);
        writer.Write(Y);
        writer.Write(Width);
        writer.Write(Height);
    }
}

internal readonly record struct PicaRaster(RasterBox Viewport, RasterBox Scissor, uint WriteMask, bool Blend, uint Factors, uint Color)
{
    internal const string SECOND = "second";
    private const string FILE_NAME = "pair.bin";
    private static readonly byte[] MAGIC = "PRC1"u8.ToArray();
    private const uint ON = 1, OFF = 0;

    internal void Write(BinaryWriter writer)
    {
        Viewport.Write(writer);
        Scissor.Write(writer);
        writer.Write(WriteMask);
        writer.Write(Blend ? ON : OFF);
        writer.Write(Factors);
        writer.Write(Color);
    }

    internal void SavePair(string directory, PicaRaster next, byte[] initial)
    {
        using var writer = new BinaryWriter(File.Open(Path.Combine(directory, FILE_NAME), FileMode.CreateNew));
        writer.Write(MAGIC);
        Write(writer);
        next.Write(writer);
        writer.Write(initial);
    }
}

internal readonly record struct PicaStep(PicaRaster Raster, PicaDepth Depth, uint[] Reference)
{
    internal const int MIN_COUNT = 3, MIN_LIT = 1, MAX_COUNT = 8;
    private const string FILE_NAME = "sequence.bin", FOLDER = "draw-{0}";
    private static readonly byte[] MAGIC = "PSQ1"u8.ToArray();
    private static readonly byte[] LIT = "PLS1"u8.ToArray();

    internal static string Folder(int index) => string.Format(System.Globalization.CultureInfo.InvariantCulture, FOLDER, index + 1);

    internal static void Save(string directory, byte[] color, uint[] depth, PicaStep[] steps, bool lightStart = false)
    {
        var minimum = lightStart ? MIN_LIT : MIN_COUNT;
        if (steps.Length < minimum || steps.Length > MAX_COUNT) throw new ArgumentOutOfRangeException(nameof(steps));

        using var writer = new BinaryWriter(File.Open(Path.Combine(directory, FILE_NAME), FileMode.CreateNew));
        writer.Write(lightStart ? LIT : MAGIC);
        writer.Write(steps.Length);
        Array.ForEach(steps, step => step.Raster.Write(writer));
        writer.Write(color);
        Array.ForEach(steps, step => step.Depth.Write(writer));
        writer.Write(MemoryMarshal.AsBytes(depth.AsSpan()));
        Array.ForEach(steps, step => writer.Write(MemoryMarshal.AsBytes(step.Reference.AsSpan())));
    }
}
