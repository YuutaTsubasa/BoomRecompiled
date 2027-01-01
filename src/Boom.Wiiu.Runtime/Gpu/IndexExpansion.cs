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

    private ref struct PackedWriter(ReadOnlySpan<ushort> source, Span<ushort> output, ushort restart, bool swap) : IPixelVisitor
    {
        private IndexExpansion _reader = new(source, default, restart, swap);
        private readonly Span<ushort> _output = output;

        public void Visit(int index) => Write(index * Vector<ushort>.Count);

        public void Write(int offset) => _reader._Read(offset).CopyTo(_output[offset..]);

        public (uint Min, uint Max) Bounds() => _reader._Bounds();
    }

    private const int BYTE_BITS = 8, START = 0;
    private readonly ReadOnlySpan<ushort> _source = source;
    private readonly Span<uint> _output = output;
    private Vector<ushort> _low = Vector<ushort>.AllBitsSet, _high;

    public void Visit(int index)
    {
        var offset = index * Vector<ushort>.Count;
        Vector.Widen(_Read(offset), out var first, out var second);
        first.CopyTo(_output[offset..]);
        second.CopyTo(_output[(offset + Vector<uint>.Count)..]);
    }

    private Vector<ushort> _Read(int offset)
    {
        var words = new Vector<ushort>(_source[offset..]);
        if (swap) words = Vector.BitwiseOr(Vector.ShiftLeft(words, BYTE_BITS), Vector.ShiftRightLogical(words, BYTE_BITS));
        var markers = Vector.Equals(words, new Vector<ushort>(restart));
        _low = Vector.Min(_low, Vector.BitwiseOr(words, markers));
        _high = Vector.Max(_high, Vector.AndNot(words, markers));
        return words;
    }

    internal static (int Written, uint Min, uint Max) Expand(ReadOnlySpan<ushort> source, Span<uint> output,
        ushort restart, bool swap)
    {
        var blocks = source.Length / Vector<ushort>.Count;
        if (!Vector.IsHardwareAccelerated || blocks == 0) return (START, uint.MaxValue, START);

        var writer = new IndexExpansion(source, output, restart, swap);
        PixelTraversal.Apply(ref writer, START, blocks);
        var (min, max) = writer._Bounds();
        return (blocks * Vector<ushort>.Count, min, max);
    }

    internal static bool CanPack(int count) => Vector.IsHardwareAccelerated && count >= Vector<ushort>.Count;

    internal static (uint Min, uint Max) Pack(ReadOnlySpan<ushort> source, Span<ushort> output, ushort restart, bool swap)
    {
        if (!CanPack(source.Length)) throw new ArgumentOutOfRangeException(nameof(source));

        if (output.Length < source.Length || source.Overlaps(output)) throw new ArgumentException(nameof(output));

        var writer = new PackedWriter(source, output, restart, swap);
        var blocks = source.Length / Vector<ushort>.Count;
        PixelTraversal.Apply(ref writer, START, blocks);
        if (source.Length % Vector<ushort>.Count != 0) writer.Write(source.Length - Vector<ushort>.Count);

        return writer.Bounds();
    }

    private (uint Min, uint Max) _Bounds()
    {
        var bounds = new VertexBounds(_low, _high);
        PixelTraversal.Apply(ref bounds, START, Vector<ushort>.Count);
        return (bounds.Min > bounds.Max ? uint.MaxValue : bounds.Min, bounds.Max);
    }
}
