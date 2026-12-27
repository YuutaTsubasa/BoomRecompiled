using System.Numerics;

namespace Boom.Wiiu.Gpu;

internal static class CubeFace
{
    private readonly ref struct Blocks(ReadOnlySpan<byte> source, Span<byte> target, AddrLib.Level layout, uint face, uint swizzle, uint bits, uint width) : IPixelVisitor
    {
        private readonly ReadOnlySpan<byte> _source = source;
        private readonly Span<byte> _target = target;

        public void Visit(int index)
        {
            var bytes = (int)bits / BYTE_BITS;
            var offset = Tiling.Offset((uint)index % width, (uint)index / width, face, bits, layout.Pitch, layout.Height, layout.TileMode, swizzle, false);
            _source.Slice(index * bytes, bytes).CopyTo(_target.Slice((int)offset, bytes));
        }
    }

    private const int BYTE_BITS = 8, BLOCK_EDGE = 4, FACES = 6, FIRST_BLOCK = 0;
    private const int BC1_BITS = 64, BC3_BITS = 128, MICRO = 2, MACRO = 4;
    internal const int MAX_EDGE = 8192;

    internal static bool Copy(ReadOnlySpan<byte> source, uint sourcePitch, Span<byte> target, uint targetPitch,
        uint edge, uint bits, uint mode, uint swizzle, uint face)
    {
        const int baseLevel = 0;
        if (face >= FACES || edge > MAX_EDGE || !BitOperations.IsPow2(edge) || bits is not (BC1_BITS or BC3_BITS) ||
            mode is not (MICRO or MACRO) || source.Overlaps(target)) return false;

        var width = Math.Max(BLOCK_EDGE, edge) / BLOCK_EDGE;
        var layout = AddrLib.CubeLevel(mode, bits, edge, baseLevel, true);
        if (sourcePitch != width || source.Length != width * width * (bits / BYTE_BITS) ||
            targetPitch != layout.Pitch || (ulong)target.Length < layout.Size) return false;

        var blocks = new Blocks(source, target, layout, face, swizzle, bits, width);
        PixelTraversal.Apply(ref blocks, FIRST_BLOCK, (int)(width * width));
        return true;
    }
}
