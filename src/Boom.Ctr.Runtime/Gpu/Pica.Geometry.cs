using static BitHelper;
using Boom.Wiiu.Gpu;

namespace Boom.Ctr.Gpu;

public static unsafe partial class Pica
{
    private struct Indices(uint at, bool wide, int[] data) : IPixelVisitor
    {
        public int Min = int.MaxValue, Max;

        public void Visit(int k)
        {
            var v = wide ? (int)M.R16(at + (uint)k * SHORT_BYTES) : (int)M.R8(at + (uint)k);
            data[k] = v;
            if (v < Min) Min = v;
            Max = Math.Max(Max, v);
        }
    }

    private const int SHORT_BYTES = 2, VERTEX_COUNT = 0x228, ATTRIBUTE_BASE = 0x200;
    private const int ATTRIBUTE_ADDRESS = 0x1FFFFFFE, ADDRESS_UNIT = 8, MAX_VERTICES = 0x10000;
    private const int PRIMITIVE_CONFIG = 0x25E, PRIMITIVE_SHIFT = 8, PAIR_MASK = 3, STRIP = 1, FAN = 2;
    private const int TRACE_LIMIT = 500, VERTEX_OFFSET = 0x22A, INDEX_BUFFER = 0x227;
    private const int ADDRESS_MASK = 0x0FFFFFFF, NO_QUERY = 0, FIRST = 0, INSTANCES = 1, NO_SAMPLES = 0;

    private const string EMPTY_DRAW = "count 0";
    private const string NO_TARGET = "no target";
    private const string VERTEX_WARNING = "vertex range {0}-{1} skipped";
    private const string RANGE_SKIP = "vertex range";
    private const string NO_PROGRAM = "no program";

    private static float _F24(uint reg) => PicaShader.Float24(REGS[reg]);

    private static void _Draw(bool indexed)
    {
        _ReplayBeginDraw();
        Draws++;
        var count = (int)REGS[VERTEX_COUNT];
        if (count == 0) { _Skip(EMPTY_DRAW); return; }

        var target = _BindTargets(out var width, out var height);
        if (target == uint.MaxValue) { _Skip(NO_TARGET); return; }

        var baseAddress = Mask(REGS[ATTRIBUTE_BASE], ATTRIBUTE_ADDRESS) * ADDRESS_UNIT;
        var (indices, min, max) = _Indices(indexed, baseAddress, count);
        var vertexCount = max - min + 1;
        if (vertexCount <= 0 || vertexCount > MAX_VERTICES) { Warn(string.Format(VERTEX_WARNING, min, max)); _Skip(RANGE_SKIP); return; }

        _LoadVertices(baseAddress, min, vertexCount);
        var program = _Program();
        if (program == 0) { _Skip(NO_PROGRAM); return; }

        if (SKIP_VS != 0 && _lastVsKey == SKIP_VS) return;

        Gl.UseProgram(program);
        _UploadUniforms(vertexCount);
        _BindTextures();
        _ApplyState(width, height);

        var topology = Extract(REGS[PRIMITIVE_CONFIG], PRIMITIVE_SHIFT, PAIR_MASK) switch { STRIP => Gl.TRIANGLE_STRIP, FAN => Gl.TRIANGLE_FAN, _ => Gl.TRIANGLES };
        var tracing = _TraceEnabled();
        _ReplayPair(indices, min, count, topology, target, width, height);
        _Submit(indices, min, count, topology, tracing, out var samples);
        _ReplayDraw(indices, min, count, topology, target, width, height);
        if (tracing) _TraceDraw(indexed, count, min, max, topology, target, width, height, program, samples, vertexCount);
        _MarkDirty();
    }

    static partial void _ReplayBeginDraw();
    static partial void _ReplayPair(int[]? indices, int min, int count, uint topology, uint target, int width, int height);
    static partial void _ReplayDraw(int[]? indices, int min, int count, uint topology, uint target, int width, int height);

    private static bool _TraceEnabled() => TRACE_FRAME > 0 && Frame >= TRACE_FRAME && _traceLines++ < TRACE_LIMIT;

    private static readonly int[] INDEX_SCRATCH = new int[MAX_VERTICES];

    private static (int[]? Data, int Min, int Max) _Indices(bool indexed, uint baseAddress, int count)
    {
        if (!indexed)
        {
            var first = (int)REGS[VERTEX_OFFSET];
            return (null, first, first + count - 1);
        }

        var info = REGS[INDEX_BUFFER];
        var at = ToVirtual(baseAddress + Mask(info, ADDRESS_MASK));
        var wide = ShiftRight(info, HIGH_BIT) != 0;
        var indices = (uint)count <= INDEX_SCRATCH.Length ? INDEX_SCRATCH : new int[count];
        var range = new Indices(at, wide, indices);
        PixelTraversal.Apply(ref range, FIRST, count);
        return (indices, range.Min, range.Max);
    }

    private static void _Submit(int[]? indices, int min, int count, uint topology, bool tracing, out uint result)
    {
        uint query = NO_QUERY;
        if (tracing) { Gl.CreateQueries(Gl.SAMPLES_PASSED, GL_COUNT, &query); Gl.BeginQuery(Gl.SAMPLES_PASSED, query); }

        if (indices != null)
        {
            fixed (int* p = indices) Gl.NamedBufferData(_indexBuffer, count * WORD_BYTES, p, Gl.STREAM_DRAW);
            Gl.VertexArrayElementBuffer(_vao, _indexBuffer);
            Gl.DrawElementsInstancedBaseVertex(topology, count, Gl.UNSIGNED_INT, null, INSTANCES, -min);
        }
        else Gl.DrawArraysInstanced(topology, FIRST, count, INSTANCES);
        result = NO_SAMPLES;
        if (!tracing) return;

        Gl.EndQuery(Gl.SAMPLES_PASSED);
        uint samples;
        Gl.GetQueryObjectuiv(query, Gl.QUERY_RESULT, &samples);
        result = samples;
    }

    private static void _MarkDirty()
    {
        if (Surfaces.Current is { } color) color.GpuDirty = true;
        if (Surfaces.CurrentDepth is not { } depth) return;

        depth.GpuDirty = true;
    }
}
