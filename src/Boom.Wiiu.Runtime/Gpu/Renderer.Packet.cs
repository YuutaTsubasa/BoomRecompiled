using static BitHelper;

namespace Boom.Wiiu.Gpu;

internal static unsafe partial class Renderer
{
    internal readonly record struct DrawArgs(uint Mode, uint Count, uint First, uint Instances, uint Type, uint Indices, int BaseVertex);

    private sealed class DrawPacket
    {
        private readonly record struct Binding(uint Unit, int Offset, int Size, uint Buffer, bool Projection, VertexSnapshots.Slice? Snapshot = null);
        private readonly record struct Texture(uint Unit, TexKind Kind, GlSurface? Surface, uint Swizzle, uint WordA, uint WordB, uint WordC);
        private static readonly byte[] EMPTY_UNIFORM = new byte[EMPTY_UNIFORM_BYTES];
        private readonly GpuState _state = new();
        private readonly DrawPayload _payload = new();
        private readonly int[] _strides = new int[VERTEX_SLOTS], _bases = new int[VERTEX_SLOTS];
        private readonly List<Binding> _bindings = [];
        private readonly List<Texture> _textures = [];
        private GlProgram _program = null!;
        private DrawArgs _args;
        private DrawRange _range;
        private int _instances, _indexBytes;
        private uint _primitive;

        public Action? Record(GpuState s, DrawArgs args)
        {
            if (M.CHECKED || _collectPhoto || Tracing || s.VertexShader == 0 || s.PixelShader == 0 || args.Count == 0) return null;

            _primitive = _Primitive(args.Mode);
            if (_primitive == uint.MaxValue) return null;

            var large = _DoublePixels(s);
            if (_Program(s, large, cachedOnly: true) is not { } program) return null;

            if (!_TargetsReady(s, program, large) || (_TvViewport(s) && program.ProjectionBank == NO_BANK)) return null;

            if (program.Vs.VertexBuffers.Any(slot => (uint)slot >= VERTEX_SLOTS)) return null;

            _args = args;
            _range = _FindBatchIndices(s, args);
            _textures.Clear();
            if (!_Textures(s.PsTex, s.PsSampler, program.Ps.Textures, EMPTY) ||
                !_Textures(s.VsTex, s.VsSampler, program.Vs.Textures, ShaderDecompiler.VS_TEXTURE_BASE)) return null;

            _program = program;
            _instances = (int)Math.Max(ENABLED, args.Instances);
            _bindings.Clear();
            if (!_Indices(s) || !_Uniforms(s) || !_Vertices(s)) return null;

            _state.CopyRasterState(s);
            return _Replay;
        }

        private static bool _TargetsReady(GpuState s, GlProgram program, bool large)
        {
            int? scale = null;
            var first = COLOR_SLOTS;
            bool Ready(int slot)
            {
                if ((uint)slot >= COLOR_SLOTS || s.Color[slot] is not { } target) return true;

                if (!Surfaces.CurrentTarget(target, out var colorScale)) return false;

                if (slot < first) { first = slot; scale = colorScale; }

                return true;
            }

            if (!program.Ps.ColorOutputs.All(Ready)) return false;

            if (s.Depth is { } depth)
            {
                if (!Surfaces.CurrentTarget(depth, out var depthScale)) return false;

                scale ??= depthScale;
            }

            return large == (scale > RenderQuality.NATIVE);
        }

        private bool _Textures(uint[] addresses, uint[][] samplers, (int Unit, TexKind Kind)[] used, int offset)
        {
            return used.All(binding =>
            {
                var (unit, kind) = binding;
                var t = addresses[unit];
                if (!Surfaces.CachedTexture(t, _args.Count, _range.CacheOffset.HasValue, out var surface)) return false;

                var swizzle = surface == null ? DISABLED : M.R32(t + COMPONENT_OFFSET);
                var words = samplers[unit];
                _textures.Add(new((uint)(offset + unit), kind, surface, swizzle, words[0], words[ENABLED], words[HALF_BYTES]));
                return true;
            });
        }

        private static DrawRange _FindBatchIndices(GpuState state, DrawArgs args)
        {
            var (mode, count, _, _, type, indices, _) = args;
            if (indices == 0 || mode == QUADS || type is not (U16_BE or U16_LE) || _shortIndices is not { } cache ||
                !ShortIndexCache.Supports(count) || !M.IsMapped(indices, count * HALF_BYTES)) return default;

            var source = new ReadOnlySpan<ushort>(M.Base + indices, (int)count);
            return cache.TryFind(indices, source, (ushort)state.RestartIndex, type == U16_BE, out var entry)
                ? _CachedRange(entry, count)
                : default;
        }

        private bool _Indices(GpuState s)
        {
            var (mode, count, first, _, type, indices, _) = _args;
            _indexBytes = EMPTY;
            if (_range.CacheOffset.HasValue) return _payload.Begin(EMPTY);

            if (indices == 0 && mode != QUADS)
            {
                _range = new(false, first, first + count - ENABLED, count);
                return _payload.Begin(EMPTY);
            }

            if (count > DrawPayload.CAPACITY / WORD_BYTES) return false;

            var size = mode == QUADS ? count / QUAD_VERTICES * QUAD_INDICES : count;
            _indexBytes = (int)size * WORD_BYTES;
            if (!_payload.Begin(_indexBytes)) return false;

            var width = type is U32_LE or U32_BE ? WORD_BYTES : HALF_BYTES;
            if (indices != 0 && !M.IsMapped(indices, count * (uint)width)) return false;

            fixed (byte* ptr = _payload.Bytes) _range = _ExpandIndices(s, mode, count, first, type, indices, size, ptr);
            return true;
        }

        private bool _Uniforms(GpuState s)
        {
            var vs = _program.Vs;
            var ps = _program.Ps;
            if (!vs.UniformBanks.All(b => _Uniform((uint)(ShaderDecompiler.VS_UNIFORM_BASE + b), s.VsUbAddr[b], s.VsUbSize[b], b == _program.ProjectionBank && _TvViewport(s)))) return false;

            if (!ps.UniformBanks.All(b => _Uniform((uint)(ShaderDecompiler.PS_UNIFORM_BASE + b), s.PsUbAddr[b], s.PsUbSize[b], false))) return false;

            if (vs.UsesRegs) s.VsRegs.CopyTo(_state.VsRegs, EMPTY);
            if (ps.UsesRegs) s.PsRegs.CopyTo(_state.PsRegs, EMPTY);
            return true;
        }

        private bool _Uniform(uint unit, uint addr, uint bytes, bool project)
        {
            if (addr == 0 || bytes == 0) return _Store(unit, DISABLED, EMPTY_UNIFORM_BYTES, false);

            var size = (int)Math.Clamp(bytes, MIN_UNIFORM_BYTES, MAX_UNIFORM_BYTES);
            return size % WORD_BYTES == 0 && _Store(unit, addr, size, project);
        }

        private bool _Store(uint binding, uint address, int size, bool projection)
        {
            var offset = _payload.Length;
            if (address != 0 && !M.IsMapped(address, (uint)size)) return false;

            if (!_payload.Append(address == 0 ? EMPTY_UNIFORM : new ReadOnlySpan<byte>(M.Base + address, size))) return false;

            _bindings.Add(new(binding, offset, size, DISABLED, projection));
            return true;
        }

        private bool _StoreVertex(uint unit, uint address, uint offset, uint length)
        {
            if (offset > uint.MaxValue - address) return false;

            var start = address + offset;
            var size = (int)length + WORD_BYTES;
            if (size < VertexSnapshots.MIN_BYTES || start == DISABLED) return _Store(unit, start, size, false);

            var at = _payload.Length;
            if (size > DrawPayload.CAPACITY - at || !M.IsMapped(start, (uint)size)) return false;

            var source = new ReadOnlySpan<byte>(M.Base + start, size);
            if ((_vertexSnapshots ??= new()).Capture(start, source) is not { } snapshot)
                return _Store(unit, start, size, false);

            if (!_payload.Reserve(size)) return false;

            _bindings.Add(new(unit, at, size, DISABLED, false, snapshot));
            return true;
        }

        private bool _Vertices(GpuState s)
        {
            Array.Clear(_bases);
            s.VbStride.AsSpan().CopyTo(System.Runtime.InteropServices.MemoryMarshal.Cast<int, uint>(_strides));
            bool Capture(int slot)
            {
                var addr = s.VbAddr[slot];
                var size = s.VbSize[slot];
                if (addr == 0 || size == 0) return true;

                var (low, high) = _VertexBounds(_program.Attribs, slot, _range, _instances, _args.BaseVertex, s.VbStride[slot], size);
                var lo = Without(low, WORD_MASK);
                var hi = Math.Min(high, size);
                if (lo >= hi) lo = DISABLED;

                var unit = (uint)(ShaderDecompiler.VERTEX_BUFFER_BASE + slot);
                if (hi - lo > VERTEX_BLOCK_BYTES)
                {
                    if (!VERTEX_BUFFERS.TryGetValue((addr, size), out var vb) || vb.Dirty) return false;

                    _bindings.Add(new(unit, EMPTY, EMPTY, vb.Buf, false));
                    return true;
                }

                if (!_StoreVertex(unit, addr, lo, hi - lo)) return false;

                _bases[slot] = (int)lo;
                return true;
            }

            if (!_program.Vs.VertexBuffers.All(Capture)) return false;

            const int view = ShaderDecompiler.VIEW_SLOT;
            if (_program.Vs.VertexBuffers.Contains(view)) return true;

            _strides[view] = BitConverter.SingleToInt32Bits(IDENTITY);
            _bases[view] = EMPTY;
            return true;
        }

        private void _Replay()
        {
            Stats.Draws++;
            var scale = _BindTargets(_state, _program.Ps.ColorOutputs);
            _ApplyState(_state, scale);
            Gl.UseProgram(_program.Id);
            fixed (byte* data = _payload.Bytes)
            {
                if (_range.Indexed && !_range.CacheOffset.HasValue) Gl.NamedBufferData(_indexBuffer, _indexBytes, data, Gl.STREAM_DRAW);
                var source = (nint)data;
                _bindings.ForEach(binding => _UploadBinding(binding, (byte*)source));
            }

            if (_program.Vs.UsesRegs) _BindRegs(ShaderDecompiler.VS_REG_BINDING, _state.VsRegs);
            if (_program.Ps.UsesRegs) _BindRegs(ShaderDecompiler.PS_REG_BINDING, _state.PsRegs);
            fixed (int* strides = _strides, bases = _bases)
                _SetVertexParameters(_state, _program, strides, bases);

            _textures.ForEach(t =>
            {
                if (t.Surface != null) t.Surface.LastUse = Surfaces.Frame;
                _BindTexture(t.Unit, t.Kind, t.Surface, t.Swizzle, [t.WordA, t.WordB, t.WordC]);
            });

            _DrawPrimitive(_state, _range, _primitive, _args.First, _instances, _args.Indices, _args.Type, _args.BaseVertex);
        }

        private static void _UploadBinding(Binding binding, byte* data)
        {
            if (binding.Buffer != 0)
            {
                Gl.BindBufferBase(Gl.SHADER_STORAGE_BUFFER, binding.Unit, binding.Buffer);
                return;
            }

            if (binding.Snapshot is { } snapshot)
            {
                if (!snapshot.TryGetUpload(Stream.Generation, out var buffer, out var offset))
                {
                    fixed (byte* bytes = snapshot.Bytes) (buffer, offset) = Stream.Push(bytes, binding.Size);
                    snapshot.Uploaded(Stream.Generation, buffer, offset);
                }

                Gl.BindBufferRange(Gl.SHADER_STORAGE_BUFFER, binding.Unit, buffer, offset, binding.Size);
                return;
            }

            var start = data + binding.Offset;
            if (binding.Projection) _WidenCamera((float*)start);
            var (buf, off) = Stream.Push(start, binding.Size);
            Gl.BindBufferRange(Gl.SHADER_STORAGE_BUFFER, binding.Unit, buf, off, binding.Size);
        }
    }

    private static VertexSnapshots? _vertexSnapshots;
    private static readonly DrawPacket?[] PACKETS = new DrawPacket[GlCommandBatch<Action>.MAX_DRAWS];

    internal static void Submit(GpuState state, DrawArgs args)
    {
        if (GpuThread.RecordingEnabled && GpuThread.TryRecordDraw(slot =>
        {
            if (slot == EMPTY) _vertexSnapshots?.RecycleAfterDrain();
            return (PACKETS[slot] ??= new()).Record(state, args);
        })) return;

        GpuThread.DrawOrInvalidate(() => Draw(state, args.Mode, args.Count, args.First, args.Instances, args.Type, args.Indices, args.BaseVertex));
    }
}
