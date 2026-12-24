using System.Runtime.InteropServices;

namespace Boom.Graphics;

internal readonly record struct PicaReplay(int Width, int Height, int TextureWidth, int TextureHeight, uint Topology, int Count, uint Filters)
{
    private const int FIRST = 0, STRIDE = 64;
    private const string FILE_NAME = "draw.bin";
    private static readonly byte[] MAGIC = "PIC1"u8.ToArray();

    internal void Save(string directory, float[] vertices, int[]? indices, int min, float[] vs, float[] fs, byte[] texture, byte[] reference)
    {
        using var file = File.Open(Path.Combine(directory, FILE_NAME), FileMode.CreateNew);
        Write(file, vertices, indices, min, vs, fs, texture, reference);
    }

    internal void Write(Stream stream, float[] vertices, int[]? indices, int min, float[] vs, float[] fs, byte[] texture, byte[] reference)
    {
        using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write(MAGIC);
        writer.Write(Width);
        writer.Write(Height);
        writer.Write(TextureWidth);
        writer.Write(TextureHeight);
        writer.Write(Topology);
        writer.Write(Count);
        writer.Write(Filters);
        Array.ForEach(Enumerable.Range(FIRST, Count).ToArray(), i =>
        {
            var vertex = indices == null ? i : indices[i] - min;
            writer.Write(MemoryMarshal.AsBytes(vertices.AsSpan(vertex * STRIDE, STRIDE)));
        });

        writer.Write(MemoryMarshal.AsBytes(vs.AsSpan()));
        writer.Write(MemoryMarshal.AsBytes(fs.AsSpan()));
        writer.Write(texture);
        writer.Write(reference);
    }
}

internal readonly record struct PicaDepth(uint Test, uint Stencil, uint Operations, uint Cull)
{
    private const string FILE_NAME = "depth.bin";
    private static readonly byte[] MAGIC = "PDS1"u8.ToArray();

    private void _Write(BinaryWriter writer)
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
        _Write(writer);
        next._Write(writer);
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

    private void _Write(BinaryWriter writer)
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
        _Write(writer);
        next._Write(writer);
        writer.Write(initial);
    }
}
