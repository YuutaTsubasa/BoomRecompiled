namespace Boom.Wiiu.Gpu;

internal static class VertexFetch
{
    private struct Bounds(Attrib[] attributes, int slot, uint first, uint last, int instances, int offset, uint stride) : IPixelVisitor
    {
        internal uint Low = uint.MaxValue, High = EMPTY;

        public void Visit(int index)
        {
            var attribute = attributes[index];
            if (attribute.Buffer != slot) return;

            var perInstance = attribute.Type == INSTANCE_ATTRIBUTE;
            var start = perInstance ? EMPTY : (ulong)((long)first + offset);
            var end = perInstance ? (ulong)(instances - SINGLE) / Math.Max(MIN_DIVISOR, attribute.Divisor) : (ulong)((long)last + offset);
            Low = (uint)Math.Min(Low, Math.Min(start * stride + attribute.Offset, uint.MaxValue));
            High = (uint)Math.Max(High, Math.Min(end * stride + attribute.Offset + ATTRIBUTE_BYTES, uint.MaxValue));
        }
    }

    private const int EMPTY = 0, SINGLE = 1, INSTANCE_ATTRIBUTE = 1, MIN_DIVISOR = 1, ATTRIBUTE_BYTES = 16;

    internal static (uint Low, uint High) Range(Attrib[] attributes, int slot, uint first, uint last, int instances,
        int offset, uint stride, uint size)
    {
        var bounds = new Bounds(attributes, slot, first, last, instances, offset, stride);
        PixelTraversal.Apply(ref bounds, EMPTY, attributes.Length);
        return bounds.Low == uint.MaxValue ? (EMPTY, size) : (bounds.Low, bounds.High);
    }
}
