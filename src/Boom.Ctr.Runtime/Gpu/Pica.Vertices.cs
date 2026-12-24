using static BitHelper;
using Boom.Wiiu.Gpu;

namespace Boom.Ctr.Gpu;

public static unsafe partial class Pica
{
    private readonly ref struct Loaders(uint baseAddress, ulong format, Span<uint> source, Span<int> stride) : IPixelVisitor
    {
        private readonly Span<uint> _source = source;
        private readonly Span<int> _stride = stride;

        public void Visit(int j)
        {
            var offset = REGS[LOADER_OFFSET + j * LOADER_STEP];
            var lo = REGS[LOADER_LOW + j * LOADER_STEP];
            var hi = REGS[LOADER_HIGH + j * LOADER_STEP];
            var components = (int)ShiftRight(hi, COMPONENT_SHIFT);
            var bytes = (int)Extract(hi, HALF_BITS, BYTE_MASK);
            var comps = Combine((ulong)lo, ShiftLeft((ulong)Mask(hi, HALF_MASK), WORD_BITS));
            var fields = new Fields(baseAddress + offset, format, _source, _stride, bytes, comps);
            PixelTraversal.Apply(ref fields, FIRST, components);
        }
    }

    private ref struct Fields(uint address, ulong format, Span<uint> source, Span<int> stride, int bytes, ulong comps) : IPixelVisitor
    {
        private readonly Span<uint> _source = source;
        private readonly Span<int> _stride = stride;
        private uint _offset;

        public void Visit(int k)
        {
            var a = (int)Extract(comps, k * NIBBLE_BITS, NIBBLE);
            if (a < ATTRIBUTE_LIMIT)
            {
                var type = (int)Extract(format, a * NIBBLE_BITS, PAIR_MASK);
                var size = (int)Extract(format, a * NIBBLE_BITS + SIZE_SHIFT, PAIR_MASK) + 1;
                var element = type switch { 0 or UNSIGNED_BYTE => BYTE_SIZE, SIGNED_SHORT => SHORT_BYTES, _ => FLOAT_BYTES };
                _offset = (uint)Mask(_offset + element - 1, Invert(element - 1));
                _source[a] = address + _offset;
                _stride[a] = bytes;
                _offset += (uint)(element * size);
            }
            else _offset = Without(_offset + ALIGN_BIAS, ALIGN_MASK) + (uint)(a - LAST_ATTRIBUTE) * WORD_BYTES;
        }
    }

    private readonly ref struct Vertices(int first, Span<uint> source, Span<int> stride, uint fixedMask,
        int attributeCount, ulong format, ulong map, float[] data) : IPixelVisitor
    {
        private readonly Span<uint> _source = source;
        private readonly Span<int> _stride = stride;

        public void Visit(int v)
        {
            var o = v * VERTEX_STRIDE;
            DEFAULT_VERTEX.CopyTo(data, o);
            var attributes = new Attributes(first + v, _source, _stride, fixedMask, format, map, data, o);
            PixelTraversal.Apply(ref attributes, FIRST, attributeCount);
        }
    }

    private readonly ref struct Attributes(int vertex, Span<uint> source, Span<int> stride, uint fixedMask,
        ulong format, ulong map, float[] data, int o) : IPixelVisitor
    {
        private readonly Span<uint> _source = source;
        private readonly Span<int> _stride = stride;

        public void Visit(int a)
        {
            var reg = (int)Extract(map, a * NIBBLE_BITS, NIBBLE);
            var d = o + reg * VEC_SIZE;
            if (Extract(fixedMask, a, FLAG) != 0 || _source[a] == 0)
            {
                var f = DEFAULTS[a];
                data[d] = f[0]; data[d + 1] = f[Y]; data[d + Z] = f[Z]; data[d + W] = f[W];
                return;
            }

            var type = (int)Extract(format, a * NIBBLE_BITS, PAIR_MASK);
            var size = (int)Extract(format, a * NIBBLE_BITS + SIZE_SHIFT, PAIR_MASK) + 1;
            var at = ToVirtual(_source[a] + (uint)(vertex * _stride[a]));
            data[d] = _Component(type, at, X);
            if (size > Y) data[d + 1] = _Component(type, at, Y);
            if (size > Z) data[d + Z] = _Component(type, at, Z);
            if (size <= W) return;

            data[d + W] = _Component(type, at, W);
        }
    }

    private const int LOADER_OFFSET = 0x203, BYTE_SIZE = 1, ALIGN_BIAS = 3;
    private const uint ALIGN_MASK = 3u;
    private const int LAST_ATTRIBUTE = 11, INITIAL_VERTICES = 1024, GROWTH_FACTOR = 2, FIXED_MASK = 0xFFF;
    private const int WORD_BITS = 32, LAYOUT_LIMIT = 40, VERTEX_BINDING = 0, FORMAT_LOW = 0x201;
    private const int FORMAT_HIGH = 0x202, ATTRIBUTE_LOW = 0x2BB, ATTRIBUTE_HIGH = 0x2BC;
    private const int ATTRIBUTE_LIMIT = 12, COMPONENT_SHIFT = 28, LOADER_LOW = 0x204, LOADER_HIGH = 0x205;
    private const int LOADER_STEP = 3, NIBBLE_BITS = 4, SIZE_SHIFT = 2, UNSIGNED_BYTE = 1, SIGNED_SHORT = 2;

    private const string LAYOUT_FORMAT = "fmt {0:X8} {1:X8} map {2:X8} {3:X8} loaders ";
    private const string LOADER_SEPARATOR = " ";
    private const string LOADER_FORMAT = "[{0:X8} {1:X8}]";
    private const string ATTRIBUTE_HEADER = "[pica] vertex layout {0} base 0x{1:X8}\n[pica]   first vertex:";
    private const string DEFAULT_ATTRIBUTE = " a{0}=default";
    private const string ATTRIBUTE_INFO = " a{0}(t{1}x{2} +{3:X}/{4})=";
    private const string ATTRIBUTE_FLOAT = "G4";
    private const string COMPONENT_SEPARATOR = ",";
    private const string END_ATTRIBUTE = "";

    private static float _Component(int type, uint at, int c) => type switch
        {
            0 => (sbyte)M.R8(at + (uint)c),
            UNSIGNED_BYTE => M.R8(at + (uint)c),
            SIGNED_SHORT => (short)M.R16(at + (uint)c * SHORT_BYTES),
            _ => BitConverter.UInt32BitsToSingle(M.R32(at + (uint)c * FLOAT_BYTES)),
        };

    private static readonly float[] DEFAULT_VERTEX = Enumerable.Range(0, 16).SelectMany(_ => new float[] {0, 0, 0, 1}).ToArray();

    private static float[] _vertexData = new float[REGISTER_COUNT * VEC_SIZE * INITIAL_VERTICES];
    private static readonly bool DEPTH_LOG = Environment.GetEnvironmentVariable("BOOM_DEPTH_LOG") == "1";
    private static readonly HashSet<string> DEPTH_STATES = new();
    private static readonly bool ATTR_LOG = Environment.GetEnvironmentVariable("BOOM_ATTR_LOG") == "1";
    private static readonly HashSet<string> ATTR_LAYOUTS = new();
    private static int _attrLogged;

    private static void _LoadVertices(uint baseAddress, int first, int vertexCount)
    {
        var need = vertexCount * VERTEX_STRIDE;
        if (_vertexData.Length < need) _vertexData = new float[need * GROWTH_FACTOR];
        var data = _vertexData;
        var attributeCount = (int)Extract(REGS[FORMAT_HIGH], COMPONENT_SHIFT, NIBBLE) + 1;
        var fixedMask = Extract(REGS[FORMAT_HIGH], HALF_BITS, FIXED_MASK);
        var format = Combine((ulong)REGS[FORMAT_LOW], ShiftLeft((ulong)Mask(REGS[FORMAT_HIGH], HALF_MASK), WORD_BITS));
        var map = Combine((ulong)REGS[ATTRIBUTE_LOW], ShiftLeft((ulong)REGS[ATTRIBUTE_HIGH], WORD_BITS));

        Span<uint> source = stackalloc uint[ATTRIBUTE_LIMIT];
        Span<int> stride = stackalloc int[ATTRIBUTE_LIMIT];
        source.Clear();
        var loaders = new Loaders(baseAddress, format, source, stride);
        PixelTraversal.Apply(ref loaders, FIRST, source.Length);
        var active = Math.Min(attributeCount, source.Length);
        if (ATTR_LOG && _attrLogged < LAYOUT_LIMIT)
            _LogAttributes(source.ToArray(), stride.ToArray(), active, format, fixedMask, first, baseAddress);

        var vertices = new Vertices(first, source, stride, fixedMask, active, format, map, data);
        PixelTraversal.Apply(ref vertices, FIRST, vertexCount);

        fixed (float* p = data) Gl.NamedBufferData(_vertexBuffer, need * FLOAT_BYTES, p, Gl.STREAM_DRAW);
        Gl.BindBufferBase(Gl.SHADER_STORAGE_BUFFER, VERTEX_BINDING, _vertexBuffer);
    }

    private static void _LogAttributes(uint[] source, int[] stride, int attributeCount, ulong format,
        uint fixedMask, int first, uint baseAddress)
    {
        var layout = string.Format(LAYOUT_FORMAT, REGS[FORMAT_LOW], REGS[FORMAT_HIGH], REGS[ATTRIBUTE_LOW], REGS[ATTRIBUTE_HIGH]) +
            string.Join(LOADER_SEPARATOR, Enumerable.Range(0, ATTRIBUTE_LIMIT).Where(j => ShiftRight(REGS[LOADER_HIGH + j * LOADER_STEP], COMPONENT_SHIFT) != 0).Select(j => string.Format(LOADER_FORMAT, REGS[LOADER_LOW + j * LOADER_STEP], REGS[LOADER_HIGH + j * LOADER_STEP])));
        if (!ATTR_LAYOUTS.Add(layout)) return;

        _attrLogged++;
        var sb = new System.Text.StringBuilder(string.Format(ATTRIBUTE_HEADER, layout, baseAddress));
        Array.ForEach(Enumerable.Range(0, attributeCount).ToArray(), a =>
        {
            if (Extract(fixedMask, a, FLAG) != 0 || source[a] == 0) { sb.Append(string.Format(DEFAULT_ATTRIBUTE, a)); return; }

            var type = (int)Extract(format, a * NIBBLE_BITS, PAIR_MASK);
            var size = (int)Extract(format, a * NIBBLE_BITS + SIZE_SHIFT, PAIR_MASK) + 1;
            var at = ToVirtual(source[a] + (uint)(first * stride[a]));
            sb.Append(string.Format(ATTRIBUTE_INFO, a, type, size, source[a] - baseAddress, stride[a]));
            Array.ForEach(Enumerable.Range(0, size).ToArray(), c =>
                sb.Append(type switch
                {
                    0 => ((sbyte)M.R8(at + (uint)c)).ToString(),
                    UNSIGNED_BYTE => M.R8(at + (uint)c).ToString(),
                    SIGNED_SHORT => ((short)M.R16(at + (uint)c * SHORT_BYTES)).ToString(),
                    _ => BitConverter.UInt32BitsToSingle(M.R32(at + (uint)c * FLOAT_BYTES)).ToString(ATTRIBUTE_FLOAT),
                }).Append(c + 1 < size ? COMPONENT_SEPARATOR : END_ATTRIBUTE));
        });
        Runtime.Log(sb.ToString());
    }
}
