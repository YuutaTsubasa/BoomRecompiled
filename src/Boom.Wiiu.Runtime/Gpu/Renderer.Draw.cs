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
    private readonly struct VertexUniforms(GpuState state, GlProgram program) : IPixelVisitor
    {
        public void Visit(int index)
        {
            var bank = program.Vs.UniformBanks[index];
            _BindUniforms((uint)(ShaderDecompiler.VS_UNIFORM_BASE + bank), state.VsUbAddr[bank], state.VsUbSize[bank],
                bank == program.ProjectionBank && _TvViewport(state));
        }
    }

    private readonly struct PixelUniforms(GpuState state, GlProgram program) : IPixelVisitor
    {
        public void Visit(int index)
        {
            var bank = program.Ps.UniformBanks[index];
            _BindUniforms((uint)(ShaderDecompiler.PS_UNIFORM_BASE + bank), state.PsUbAddr[bank], state.PsUbSize[bank]);
        }
    }

    private readonly ref struct VertexBindings(GpuState state, GlProgram program, DrawRange range, int instances,
        int baseVertex, Span<int> bases) : IPixelVisitor
    {
        private readonly Span<int> _bases = bases;

        public void Visit(int index)
        {
            var slot = program.Vs.VertexBuffers[index];
            var size = state.VbSize[slot];
            var (low, high) = _VertexBounds(program.Attribs, slot, range, instances, baseVertex, state.VbStride[slot], size);
            _bases[slot] = _BindVertexBuffer((uint)(ShaderDecompiler.VERTEX_BUFFER_BASE + slot), state.VbAddr[slot],
                size, Without(low, WORD_MASK), high);
        }
    }

    public static void Draw(GpuState s, uint mode, uint count, uint first, uint instances, uint indexType, uint indices, int baseVertex)
    {
        Stats.Draws++;
        if (s.VertexShader == 0 || s.PixelShader == 0 || count == 0) { Stats.Skipped++; return; }

        var prim = _Primitive(mode);
        if (prim == uint.MaxValue) { _Warn(string.Format(PRIMITIVE_ERROR, mode)); Stats.Skipped++; return; }

        _phaseT = System.Diagnostics.Stopwatch.GetTimestamp();
        var doublePixels = _DoublePixels(s);
        var prog = _Program(s, doublePixels);
        if (prog is null) { Stats.Skipped++; return; }

        _Phase(PROGRAM_PHASE);
        if (_collectPhoto) _BeforeInterface(s, prog);
        var scale = _BindTargets(s, prog.Ps.ColorOutputs);
        if (doublePixels != (scale > RenderQuality.NATIVE))
        {
            prog = _Program(s, !doublePixels);
            if (prog is null) { Stats.Skipped++; return; }
        }

        _ApplyState(s, scale);
        Gl.UseProgram(prog.Id);

        _Phase(STATE_PHASE);

        var inst = (int)Math.Max(ENABLED, instances);
        var range = _PrepareIndices(s, mode, count, first, indexType, indices);
        _BindShaderResources(s, prog);
        _BindVertices(s, prog, range, inst, baseVertex);
        _Phase(VERTEX_PHASE);
        _BindTextures(s.PsTex, s.PsSampler, prog.Ps.Textures, EMPTY);
        _BindTextures(s.VsTex, s.VsSampler, prog.Vs.Textures, ShaderDecompiler.VS_TEXTURE_BASE);
        _Phase(TEXTURE_PHASE);
        if (Tracing) _CapturePass(s, prog, mode, count, range.Indexed, range.Min, range.Max);
        _DrawPrimitive(s, range, prim, first, inst, indices, indexType, baseVertex);
    }

    private static uint _Primitive(uint mode)
    {
        const uint points = 1, lines = 2, strip = 3, triangles = 4, fan = 5, triangleStrip = 6, quadStrip = 0x14;
        return mode switch
        {
            points => Gl.POINTS,
            lines => Gl.LINES,
            strip => Gl.LINE_STRIP,
            triangles or QUADS => Gl.TRIANGLES,
            fan => Gl.TRIANGLE_FAN,
            triangleStrip or quadStrip => Gl.TRIANGLE_STRIP,
            LINE_LOOP => Gl.LINE_LOOP,
            _ => uint.MaxValue,
        };
    }

    private const int PROGRAM_PHASE = 0, STATE_PHASE = 1, VERTEX_PHASE = 2, TEXTURE_PHASE = 3;
    private const int U16_LE = 0, U32_LE = 1, U16_BE = 4, U32_BE = 9;
    private const int QUAD_VERTICES = 4, QUAD_INDICES = 6;

    private static DrawRange _PrepareIndices(GpuState state, uint mode, uint count, uint first, uint type, uint indices)
    {
        if (indices == 0 && mode != QUADS) return new(false, first, first + count - 1, count);

        if (GpuThread.BATCH_COMMANDS && mode != QUADS && type is U16_LE or U16_BE && ShortIndexCache.Supports(count))
            return _CachedIndices(state, count, type, indices);

        var size = mode == QUADS ? count / QUAD_VERTICES * QUAD_INDICES : count;
        var bytes = checked((int)size * WORD_BYTES);
        var data = _Staging(bytes);
        fixed (byte* address = data)
        {
            var range = _ExpandIndices(state, mode, count, first, type, indices, size, address);
            Gl.NamedBufferData(_indexBuffer, bytes, address, Gl.STREAM_DRAW);
            return range;
        }
    }

    private static ShortIndexCache? _shortIndices;
    private static uint _shortBuffer;

    private static DrawRange _CachedIndices(GpuState state, uint count, uint type, uint indices)
    {
        var cache = _shortIndices ??= new(_UploadIndices);
        var source = new ReadOnlySpan<ushort>(M.Base + indices, (int)count);
        var staging = MemoryMarshal.Cast<byte, ushort>(_Staging(source.Length * HALF_BYTES));
        var entry = cache.Get(indices, source, (ushort)state.RestartIndex, type == U16_BE, staging);
        return _CachedRange(entry, count);
    }

    private static DrawRange _CachedRange(ShortIndexCache.Slice entry, uint count) =>
        new(true, entry.Min > entry.Max ? DISABLED : entry.Min, entry.Max, count, entry.ByteOffset);

    private static void _UploadIndices(int offset, ReadOnlySpan<ushort> data)
    {
        if (_shortBuffer == 0)
        {
            uint buffer;
            Gl.CreateBuffers(ENABLED, &buffer);
            _shortBuffer = buffer;
        }

        if (offset == 0) Gl.NamedBufferData(_shortBuffer, ShortIndexCache.CAPACITY_BYTES, null, Gl.STREAM_DRAW);
        fixed (ushort* source = data)
            Gl.NamedBufferSubData(_shortBuffer, offset, data.Length * HALF_BYTES, source);
    }

    private static DrawRange _ExpandIndices(GpuState state, uint mode, uint count, uint first, uint type, uint indices, uint size, byte* address)
    {
        var restart = type is U32_LE or U32_BE ? state.RestartIndex : Mask(state.RestartIndex, HALF_MASK);
        var writer = new IndexWriter((uint*)address, first, indices, type, restart);
        if (mode == QUADS)
        {
            var quads = new QuadWriter(writer);
            PixelTraversal.Apply(ref quads, EMPTY, (int)(count / QUAD_VERTICES));
            writer = quads.Indices;
        }
        else if (type is U32_LE or U32_BE) PixelTraversal.Apply(ref writer, EMPTY, (int)size);
        else
        {
            var (written, min, max) = IndexExpansion.Expand(new ReadOnlySpan<ushort>(M.Base + indices, (int)size),
                new Span<uint>(address, (int)size), (ushort)restart, type == U16_BE);
            writer.Min = min;
            writer.Max = max;
            PixelTraversal.Apply(ref writer, written, (int)size - written);
        }

        return new(true, writer.Min > writer.Max ? DISABLED : writer.Min, writer.Max, size);
    }

    private static void _BindShaderResources(GpuState s, GlProgram prog)
    {
        var vertex = new VertexUniforms(s, prog);
        var pixel = new PixelUniforms(s, prog);
        PixelTraversal.Apply(ref vertex, EMPTY, prog.Vs.UniformBanks.Length);
        PixelTraversal.Apply(ref pixel, EMPTY, prog.Ps.UniformBanks.Length);
        if (prog.Vs.UsesRegs) _BindRegs(ShaderDecompiler.VS_REG_BINDING, s.VsRegs);
        if (!prog.Ps.UsesRegs) return;

        _BindRegs(ShaderDecompiler.PS_REG_BINDING, s.PsRegs);
    }

    private static void _BindVertices(GpuState s, GlProgram prog, DrawRange range, int instances, int baseVertex)
    {
        var strides = stackalloc int[VERTEX_SLOTS];
        var bases = stackalloc int[VERTEX_SLOTS];
        var offsets = new Span<int>(bases, VERTEX_SLOTS);
        offsets.Clear();
        s.VbStride.AsSpan().CopyTo(new Span<uint>(strides, VERTEX_SLOTS));
        var bindings = new VertexBindings(s, prog, range, instances, baseVertex, offsets);
        PixelTraversal.Apply(ref bindings, EMPTY, prog.Vs.VertexBuffers.Length);

        _SetView(s, prog, range, strides, bases);
        _SetVertexParameters(s, prog, strides, bases);
    }

    private static void _SetVertexParameters(GpuState s, GlProgram prog, int* strides, int* bases)
    {
        if (prog.StrideLoc >= 0) Gl.ProgramUniform1iv(prog.Id, prog.StrideLoc, VERTEX_SLOTS, strides);
        if (prog.BaseLoc >= 0) Gl.ProgramUniform1iv(prog.Id, prog.BaseLoc, VERTEX_SLOTS, bases);
        if (prog.AlphaFuncLoc >= 0) Gl.ProgramUniform1i(prog.Id, prog.AlphaFuncLoc, s.AlphaTest ? (int)s.AlphaFunc : WRAP_MASK);
        if (prog.AlphaRefLoc < 0) return;

        Gl.ProgramUniform1f(prog.Id, prog.AlphaRefLoc, s.AlphaRef);
    }

    private static (uint Low, uint High) _VertexBounds(Attrib[] attribs, int slot, DrawRange range, int instances,
        int baseVertex, uint stride, uint size)
    {
        const int instanceAttribute = 1, minimumDivisor = 1, attributeBytes = 16;
        uint low = uint.MaxValue, high = EMPTY;
        var offset = range.Indexed ? baseVertex : EMPTY;
        Array.ForEach(attribs, a =>
        {
            if (a.Buffer != slot) return;

            var perInstance = a.Type == instanceAttribute;
            var start = perInstance ? DISABLED : (ulong)((long)range.Min + offset);
            var end = perInstance ? (ulong)(instances - 1) / Math.Max(minimumDivisor, a.Divisor) : (ulong)((long)range.Max + offset);
            low = (uint)Math.Min(low, Math.Min(start * stride + a.Offset, uint.MaxValue));
            high = (uint)Math.Max(high, Math.Min(end * stride + a.Offset + attributeBytes, uint.MaxValue));
        });
        return low == uint.MaxValue ? (DISABLED, size) : (low, high);
    }

    private static void _CapturePass(GpuState s, GlProgram prog, uint mode, uint count, bool indexed, uint minIndex, uint maxIndex)
    {
        var rt = s.Color[0] is { } c0 ? Surfaces.Target(c0) : null;
        if (_traceRt is not null && rt != _traceRt && _dumps < DUMP_LIMIT)
        {
            DumpSurface(_traceRt, string.Format(COLOR_PASS, _tracePass));
            if (_traceRt1 is not null) DumpSurface(_traceRt1, string.Format(SECOND_PASS, _tracePass));
            _tracePass++;
        }

        _traceRt1 = s.Color[ENABLED] is { } c1 && Array.IndexOf(prog.Ps.ColorOutputs, ENABLED) >= 0 ? Surfaces.Target(c1) : null;
        if (_pendingRt1 is not null) { DumpSurface(_pendingRt1, SECOND_OUTPUT); _pendingRt1 = null; }

        if (_traceRt1 is { Address: TRACED_ADDRESS } && _rt1Dumps < COLOR_SLOTS) { _rt1Dumps++; _pendingRt1 = _traceRt1; Log.Write(string.Format(NEXT_DUMP, prog.Name)); }

        _traceRt = rt;
        _TraceDraw(s, prog, mode, count, indexed, minIndex, maxIndex);
    }

    private static void _DrawPrimitive(GpuState s, DrawRange range, uint prim, uint first, int inst,
        uint indices, uint indexType, int baseVertex)
    {
        if (!range.Indexed)
        {
            Gl.DrawArraysInstanced(prim, (int)first, (int)range.Count, inst);
            return;
        }

        var restart = prim is Gl.TRIANGLE_STRIP or Gl.LINE_STRIP or Gl.TRIANGLE_FAN;
        if (restart)
        {
            Gl.Enable(Gl.PRIMITIVE_RESTART);
            Gl.PrimitiveRestartIndex(indexType is U32_LE or U32_BE ? s.RestartIndex : Mask(s.RestartIndex, HALF_MASK));
        }

        if (range.CacheOffset is { } offset)
        {
            Gl.VertexArrayElementBuffer(_vao, _shortBuffer);
            Gl.DrawElementsInstancedBaseVertex(prim, (int)range.Count, Gl.UNSIGNED_SHORT, (void*)offset, inst, baseVertex);
            Gl.VertexArrayElementBuffer(_vao, _indexBuffer);
        }
        else Gl.DrawElementsInstancedBaseVertex(prim, (int)range.Count, Gl.UNSIGNED_INT, null, inst, indices == 0 ? EMPTY : baseVertex);

        if (!restart) return;

        Gl.Disable(Gl.PRIMITIVE_RESTART);
    }
}
