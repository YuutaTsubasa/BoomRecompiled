using System.Numerics;

namespace Boom.Wiiu.Gpu;

internal ref struct IndexExpansion(ReadOnlySpan<ushort> source, Span<uint> output, ushort restart, bool swap) : IPixelVisitor
{
    private struct VertexBounds(Vector<ushort> low, Vector<ushort> high) : IPixelVisitor
    {
        internal ushort Min = ushort.MaxValue, Max;

        public void Visit(int index)
        {
            Min = Math.Min(Min, low[index]);
            Max = Math.Max(Max, high[index]);
        }
    }

    private const int BYTE_BITS = 8, START = 0;
    private readonly ReadOnlySpan<ushort> _source = source;
    private readonly Span<uint> _output = output;
    private Vector<ushort> _low = Vector<ushort>.AllBitsSet, _high;

    public void Visit(int index)
    {
        var offset = index * Vector<ushort>.Count;
        var words = new Vector<ushort>(_source[offset..]);
        if (swap) words = Vector.BitwiseOr(Vector.ShiftLeft(words, BYTE_BITS), Vector.ShiftRightLogical(words, BYTE_BITS));
        Vector.Widen(words, out var first, out var second);
        first.CopyTo(_output[offset..]);
        second.CopyTo(_output[(offset + Vector<uint>.Count)..]);

        var markers = Vector.Equals(words, new Vector<ushort>(restart));
        _low = Vector.Min(_low, Vector.BitwiseOr(words, markers));
        _high = Vector.Max(_high, Vector.AndNot(words, markers));
    }

    internal static (int Written, uint Min, uint Max) Expand(ReadOnlySpan<ushort> source, Span<uint> output,
        ushort restart, bool swap)
    {
        var blocks = source.Length / Vector<ushort>.Count;
        if (!Vector.IsHardwareAccelerated || blocks == 0) return (START, uint.MaxValue, START);

        var writer = new IndexExpansion(source, output, restart, swap);
        PixelTraversal.Apply(ref writer, START, blocks);
        var bounds = new VertexBounds(writer._low, writer._high);
        PixelTraversal.Apply(ref bounds, START, Vector<ushort>.Count);
        return (blocks * Vector<ushort>.Count, bounds.Min > bounds.Max ? uint.MaxValue : bounds.Min, bounds.Max);
    }
}
