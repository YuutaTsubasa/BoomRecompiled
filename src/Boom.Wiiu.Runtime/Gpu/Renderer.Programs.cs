using static BitHelper;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using SDL;
using static SDL.SDL3;

namespace Boom.Wiiu.Gpu;

internal static unsafe partial class Renderer
{
    private static ulong _Mix(ulong h, ulong v) => Xor(h, v) * HASH_PRIME + ShiftRight(h, HASH_SHIFT);

    private struct WordHash(ulong* words) : IPixelVisitor
    {
        public ulong Value = HASH_SEED;
        public void Visit(int index) => Value = _Mix(Value, words[index]);
    }

    private ref struct TextureHash(GpuState state, Span<TexKind> vertex, Span<TexKind> pixel, ulong seed) : IPixelVisitor
    {
        private readonly Span<TexKind> _vertex = vertex;
        private readonly Span<TexKind> _pixel = pixel;
        public ulong Value = seed;

        public void Visit(int index)
        {
            _vertex[index] = _Kind(state.VsTex[index]);
            _pixel[index] = _Kind(state.PsTex[index]);
            Value = _Mix(Value, Combine((ulong)_vertex[index], ShiftLeft((ulong)_pixel[index], KIND_SHIFT)));
        }

        private static TexKind _Kind(uint address) => address == 0 ? TexKind.Tex2D : Surfaces.Kind(M.R32(address));
    }

    private const int KIND_SHIFT = 8, HASH_BLOCK_BYTES = sizeof(ulong);

    private static ulong _HashBytes(uint addr, uint size)
    {
        var hash = new WordHash((ulong*)(M.Base + addr));
        PixelTraversal.Apply(ref hash, EMPTY, (int)(size / HASH_BLOCK_BYTES));
        return hash.Value;
    }

    private static bool _Valid(uint ptr, uint size) => size is > 0 and < MAX_SHADER_BYTES && ptr >= MEMORY_START && (ulong)ptr + size <= MEMORY_END;

    private static ulong _CodeHash(uint ptr, uint size)
    {
        lock (CODE_HASHES)
        {
            if (!CODE_HASHES.TryGetValue((ptr, size), out var h)) CODE_HASHES[(ptr, size)] = h = _HashBytes(ptr, size);
            return h;
        }
    }

    public static void InvalidateShaders() { lock (CODE_HASHES) CODE_HASHES.Clear(); }

    private static uint[] _ReadWords(uint addr, uint size, bool swap)
    {
        var w = new uint[size / WORD_BYTES];
        var source = new ReadOnlySpan<uint>(M.Base + addr, w.Length);
        if (swap) BinaryPrimitives.ReverseEndianness(source, w);
        else source.CopyTo(w);
        return w;
    }

    private static bool _DoublePixels(GpuState state)
    {
        if (RenderQuality.CURRENT is { Television: RenderQuality.NATIVE, Shadows: RenderQuality.NATIVE }) return false;

        var target = state.Color[EMPTY] ?? state.Depth;
        if (target == null) return false;

        var d = target.Surface;
        return RenderQuality.CURRENT.Scale(d.Width, d.Height, d.Format, target.IsDepth, d.Dim) > RenderQuality.NATIVE;
    }

    private static GlProgram? _Program(GpuState s, bool doublePixels, bool cachedOnly = false)
    {
        uint vs = s.VertexShader, ps = s.PixelShader;
        uint vsSize = M.R32(vs + VS_LENGTH), vsPtr = M.R32(vs + VS_POINTER), psSize = M.R32(ps + PS_LENGTH), psPtr = M.R32(ps + PS_POINTER);
        if (vsPtr == 0) vsPtr = M.R32(vs + VS_RESOURCE);
        if (psPtr == 0) psPtr = M.R32(ps + PS_RESOURCE);
        if (!_Valid(vsPtr, vsSize) || !_Valid(psPtr, psSize))
        {
            if (cachedOnly) return null;

            _Warn(string.Format(INVALID_PROGRAM, vs, vsPtr, vsSize, ps, psPtr, psSize));
            return null;
        }

        var key = _Mix(_Mix(_CodeHash(vsPtr, vsSize), _CodeHash(psPtr, psSize)), Xor(_HashBytes(vs, VS_LENGTH), _HashBytes(ps, PS_LENGTH) * HASH_FACTOR));
        var (buffer, bytes) = Gx2State.FetchLayout(s.FetchShader);
        if (bytes != 0) key = _Mix(key, _HashBytes(buffer, bytes));
        Span<TexKind> vsKinds = stackalloc TexKind[TEXTURE_SLOTS];
        Span<TexKind> psKinds = stackalloc TexKind[TEXTURE_SLOTS];
        var hash = new TextureHash(s, vsKinds, psKinds, key);
        PixelTraversal.Apply(ref hash, EMPTY, TEXTURE_SLOTS);
        key = hash.Value;
        if (doublePixels) key = _Mix(key, HASH_SEED);
        if (PROGRAMS.TryGetValue(key, out var prog)) return prog;

        if (cachedOnly) return null;

        return _Compile(s, vsKinds.ToArray(), psKinds.ToArray(), key, vs, ps, vsSize, psSize, vsPtr, psPtr, doublePixels);
    }

    private static GlProgram? _Compile(GpuState s, TexKind[] vsKinds, TexKind[] psKinds, ulong key,
        uint vs, uint ps, uint vsSize, uint psSize, uint vsPtr, uint psPtr, bool doublePixels)
    {
        GlProgram? prog;
        var pair = new ShaderPair
        {
            DoublePixels = doublePixels,
            VsCode = _ReadWords(vsPtr, vsSize, false),
            PsCode = _ReadWords(psPtr, psSize, false),
            VsRegs = _ReadWords(vs, VS_LENGTH, true),
            PsRegs = _ReadWords(ps, PS_LENGTH, true),
            Attribs = Gx2State.Attribs(s.FetchShader),
            VsTex = vsKinds,
            PsTex = psKinds,
        };
        string vsSrc, psSrc;
        ShaderDecompiler.StageInfo vi, pi;
        try { (vsSrc, psSrc, vi, pi) = ShaderDecompiler.Translate(pair); }
        catch (Exception e)
        {
            _Warn(string.Format(TRANSLATE_ERROR, vsPtr, psPtr, e.Message));
            PROGRAMS[key] = null;
            return null;
        }

        vi.Unsupported.Concat(pi.Unsupported).ToList().ForEach(u => _Warn(string.Format(UNSUPPORTED_FEATURE, u)));
        var name = string.Format(SHADER_NAME, vsPtr, psPtr, Mask(key, HALF_MASK));
        if (ShaderDump.Dir is not null)
        {
            Directory.CreateDirectory(ShaderDump.Dir);
            File.WriteAllText(Path.Combine(ShaderDump.Dir, name + VERTEX_EXT), vsSrc);
            File.WriteAllText(Path.Combine(ShaderDump.Dir, name + PIXEL_EXT), psSrc);
        }

        var tc = Stopwatch.GetTimestamp();
        if (ShaderDump.Dir is not null && Directory.Exists(ShaderDump.Dir))
        {
            var ov = Directory.GetFiles(ShaderDump.Dir, string.Format(OVERRIDE_PATTERN, Mask(key, HALF_MASK))).FirstOrDefault();
            if (ov is not null) { psSrc = File.ReadAllText(ov); Log.Write(string.Format(OVERRIDE_TRACE, name, Path.GetFileName(ov))); }
        }

        var id = _Link(vsSrc, psSrc, out var vlog, out var flog, out var llog, out var sample);
        var end = Stopwatch.GetTimestamp();
        Stats.CompileTicks += end - tc;
        if (sample is { } timing)
        {
            const int pendingFrame = 1;
            const double cacheHitBuildMs = 0;
            const string timingLog = "[gpu] GL frame={0} reused={1} lookup_ms={2:F3} build_ms={3:F3}";
            var lookup = Stopwatch.GetElapsedTime(timing.Start, timing.Restored).TotalMilliseconds;
            var build = timing.Hit ? cacheHitBuildMs : Stopwatch.GetElapsedTime(timing.Restored, end).TotalMilliseconds;
            Log.Write(string.Format(System.Globalization.CultureInfo.InvariantCulture, timingLog,
                Surfaces.Frame + pendingFrame, timing.Hit, lookup, build));
        }

        if (id == 0)
        {
            _Warn(string.Format(COMPILE_FAILURE, name, vlog, flog, llog));
            var dir = ShaderDump.Dir ?? FAILURE_PATH;
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, name + VERTEX_EXT), vsSrc);
            File.WriteAllText(Path.Combine(dir, name + PIXEL_EXT), psSrc);
            PROGRAMS[key] = null;
            return null;
        }

        if (Vulkan.Requested) Vulkan.Resources(id, vi, pi);
        Gl.Predict(psPtr, pair, id);
        prog = new GlProgram
        {
            Id = id,
            Attribs = pair.Attribs,
            ProjectionBank = _ProjectionBank(vsSrc),
            Vs = vi,
            Ps = pi,
            Name = name,
            StrideLoc = Gl.Uniform(id, STRIDE_NAME),
            BaseLoc = Gl.Uniform(id, BASE_NAME),
            AlphaFuncLoc = Gl.Uniform(id, ALPHA_FUNC_NAME),
            AlphaRefLoc = Gl.Uniform(id, ALPHA_REF_NAME),
        };
        PROGRAMS[key] = prog;
        Stats.Programs++;
        return prog;
    }

    private static uint _Link(string vsSrc, string psSrc, out string vlog, out string flog, out string llog,
        out (long Start, long Restored, bool Hit)? sample)
    {
        var profile = Display.STORY is { Session: null } && !Vulkan.Requested;
        const long noTimestamp = 0;
        var start = profile ? Stopwatch.GetTimestamp() : noTimestamp;
        string? path = null;
        var id = Vulkan.Requested ? EMPTY : Gl.Restore(vsSrc, psSrc, out path);
        sample = profile ? (start, Stopwatch.GetTimestamp(), id != 0) : null;
        vlog = flog = llog = string.Empty;
        if (id == 0)
        {
            var v = Gl.Compile(Gl.VERTEX_SHADER, vsSrc, out vlog, psSrc);
            var f = Gl.Compile(Gl.FRAGMENT_SHADER, psSrc, out flog);
            if (v != 0 && f != 0) id = Gl.LinkCached(v, f, path, out llog);
            if (v != 0) Gl.DeleteShader(v);
            if (f != 0) Gl.DeleteShader(f);
        }

        return id;
    }
}
