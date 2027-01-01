using static BitHelper;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using SDL;
using static SDL.SDL3;

namespace Boom.Wiiu.Gpu;

internal static unsafe partial class Renderer
{
    private readonly record struct DrawRange(bool Indexed, uint Min, uint Max, uint Count, int? CacheOffset = null);

    private unsafe struct IndexWriter(uint* output, uint first, uint indices, uint type, uint restart) : IPixelVisitor
    {
        private const int THIRD = 2, FOURTH = 3, FIFTH = 4, SIXTH = 5;
        public uint Min = uint.MaxValue;
        public uint Max;

        private uint _Read(uint index)
        {
            if (indices == 0) return first + index;

            if (type is U32_LE or U32_BE)
            {
                var word = *(uint*)(M.Base + indices + index * WORD_BYTES);
                return type == U32_BE ? BinaryPrimitives.ReverseEndianness(word) : word;
            }

            var half = *(ushort*)(M.Base + indices + index * HALF_BYTES);
            return type == U16_BE ? BinaryPrimitives.ReverseEndianness(half) : half;
        }

        private void _Write(int index, uint value)
        {
            output[index] = value;
            if (value == restart) return;

            Min = Math.Min(Min, value);
            Max = Math.Max(Max, value);
        }

        public void Visit(int index) => _Write(index, _Read((uint)index));

        public void Quad(int index)
        {
            var offset = index * QUAD_INDICES;
            var start = (uint)index * QUAD_VERTICES;
            var a = _Read(start);
            var b = _Read(start + 1);
            var c = _Read(start + THIRD);
            var d = _Read(start + FOURTH);
            _Write(offset, a);
            _Write(offset + 1, b);
            _Write(offset + THIRD, c);
            _Write(offset + FOURTH, a);
            _Write(offset + FIFTH, c);
            _Write(offset + SIXTH, d);
        }
    }

    private struct QuadWriter(IndexWriter writer) : IPixelVisitor
    {
        public IndexWriter Indices = writer;
        public void Visit(int index) => Indices.Quad(index);
    }
}
