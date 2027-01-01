using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class IndexTests
{
    internal static void IndexBounds()
    {
        const int firstIndex = 0, batches = 17, tail = 3, seed = 71, shortCount = 2, scalarOnly = 0;
        const ushort marker = 523, vertexOrigin = 0;
        var lanes = System.Numerics.Vector<ushort>.Count;
        var count = lanes * batches + tail;
        var random = new Random(seed);
        var values = Enumerable.Range(firstIndex, count).Select(_ => (ushort)random.Next(ushort.MaxValue)).ToArray();
        values[firstIndex] = marker;
        values[lanes] = marker;
        values[lanes - 1] = ushort.MaxValue;
        values[count - 1] = vertexOrigin;
        Verify(values, marker);
        Enumerable.Range(firstIndex, lanes).ToList().ForEach(extra => Verify(values[..(lanes + extra)], marker));
        Verify(values, ushort.MaxValue);
        Verify(values[..shortCount], marker);
        Verify([], marker);
        Verify(Enumerable.Repeat(marker, count).ToArray(), marker);
        Verify(Enumerable.Repeat(vertexOrigin, lanes).ToArray(), marker);
        Verify(Enumerable.Repeat(ushort.MaxValue, lanes).ToArray(), marker);

        static void Verify(ushort[] values, ushort marker)
        {
            Array.ForEach(new[] { false, true }, swap =>
            {
                var input = swap ? values.Select(System.Buffers.Binary.BinaryPrimitives.ReverseEndianness).ToArray() : values;
                var output = Enumerable.Repeat(uint.MaxValue, input.Length).ToArray();
                var (written, min, max) = Wiiu.Gpu.IndexExpansion.Expand(input, output, marker, swap);
                var lanes = System.Numerics.Vector<ushort>.Count;
                Equal(System.Numerics.Vector.IsHardwareAccelerated ? input.Length / lanes * lanes : scalarOnly, written);
                Equal(true, values.Take(written).Select(x => (uint)x).SequenceEqual(output.Take(written)));
                Equal(true, output.Skip(written).All(x => x == uint.MaxValue));
                var vertices = values.Take(written).Where(x => x != marker).Select(x => (uint)x).ToArray();
                Equal(vertices.DefaultIfEmpty(uint.MaxValue).Min(), min);
                Equal(vertices.DefaultIfEmpty().Max(), max);
                Equal(written != scalarOnly, Wiiu.Gpu.IndexExpansion.CanPack(input.Length));
                if (written == scalarOnly) return;

                var packed = new ushort[input.Length + 1];
                packed[^1] = marker;
                var limits = Wiiu.Gpu.IndexExpansion.Pack(input, packed.AsSpan(firstIndex, input.Length), marker, swap);
                var valid = values.Where(x => x != marker).Select(x => (uint)x).ToArray();
                Equal(true, values.AsSpan().SequenceEqual(packed.AsSpan(firstIndex, input.Length)));
                Equal(marker, packed[^1]);
                Equal(valid.DefaultIfEmpty(uint.MaxValue).Min(), limits.Min);
                Equal(valid.DefaultIfEmpty().Max(), limits.Max);
            });
        }
    }

    internal static void IndexReuse()
    {
        const int small = 2048, first = 0, next = 1, count = small + next;
        const uint address = 0x1000;
        const ushort marker = 0xFFFF, original = 0x0102, changed = 0x0304, swapped = 0x0403;
        const int indexBytes = sizeof(ushort), capacity = Wiiu.Gpu.ShortIndexCache.CAPACITY_BYTES / indexBytes;
        Equal(false, Wiiu.Gpu.ShortIndexCache.Supports(small));
        Equal(false, Wiiu.Gpu.ShortIndexCache.Supports(capacity + next));
        if (!System.Numerics.Vector.IsHardwareAccelerated) return;

        var writes = new List<(int Offset, ushort Last)>();
        var cache = new Wiiu.Gpu.ShortIndexCache((offset, data) => writes.Add((offset, data[^next])));
        var input = Enumerable.Repeat(marker, count).ToArray();
        var scratch = new ushort[capacity];
        Throws<ArgumentException>(() => cache.Get(address, input, marker, false, []));
        Throws<ArgumentException>(() => Wiiu.Gpu.IndexExpansion.Pack(input, input, marker, true));
        input[^next] = original;
        Equal(false, cache.TryFind(address, input, marker, false, out _));
        var saved = cache.Get(address, input, marker, false, scratch);
        Equal(true, cache.TryFind(address, input, marker, false, out var found));
        Equal(saved, found);
        Equal(false, cache.TryFind(address, input, marker, true, out _));
        Equal(false, cache.TryFind(address, input, changed, false, out _));
        Equal(false, cache.TryFind(address + next, input, marker, false, out _));
        Equal(false, cache.TryFind(address, input.AsSpan(next), marker, false, out _));
        Equal((first, original), writes.Single());
        Equal((uint)original, saved.Min);
        Equal(saved.Min, saved.Max);
        Equal(saved, cache.Get(address, input, marker, false, scratch));
        Equal(next, writes.Count);
        input[^next] = changed;
        Equal(false, cache.TryFind(address, input, marker, false, out _));
        Equal(next, writes.Count);
        var replacement = cache.Get(address, input, marker, false, scratch);
        Equal((count * indexBytes, changed), writes[^next]);
        Equal((uint)changed, replacement.Max);
        Equal((uint)swapped, cache.Get(address, input, marker, true, scratch).Min);
        Equal((uint)marker, cache.Get(address, input, changed, false, scratch).Min);
        Equal(false, replacement == cache.Get(address + next, input, marker, false, scratch));
        var full = new ushort[capacity];
        Equal(first, cache.Get(address, full, marker, false, scratch).ByteOffset);
        Equal(first, cache.Get(address, input, marker, false, scratch).ByteOffset);
        Equal((first, changed), writes[^next]);
        Equal(first, cache.Get(address, full, marker, false, scratch).ByteOffset);
        Equal((first, (ushort)first), writes[^next]);
        Equal(false, cache.TryFind(address, input, marker, false, out _));
    }
}
