using System.Runtime.InteropServices;

namespace Boom.Graphics;

internal readonly record struct PicaReplay(int Width, int Height, int TextureWidth, int TextureHeight, uint Topology, int Count, uint Filters)
{
    private const int FIRST = 0, STRIDE = 64;
    private const string FILE_NAME = "draw.bin";
    private static readonly byte[] MAGIC = "PIC1"u8.ToArray();

    internal void Save(string directory, float[] vertices, int[]? indices, int min, float[] vs, float[] fs, byte[] texture, byte[] reference)
    {
        using var writer = new BinaryWriter(File.Open(Path.Combine(directory, FILE_NAME), FileMode.CreateNew));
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
