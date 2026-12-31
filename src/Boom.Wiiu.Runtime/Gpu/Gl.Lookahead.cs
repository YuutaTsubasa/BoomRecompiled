using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using static SDL.SDL3;

namespace Boom.Wiiu.Gpu;

internal static unsafe partial class Gl
{
    private const uint COMPLETION_STATUS = 0x91B1, SEARCH_BYTES = 512 * 1024;
    private const string FAILED_PREDICTION = "[gpu] skipped shader prediction: {0}";
    private const int MAX_PENDING = 32, MAX_SOURCES = 2048, MAX_RETAINED = 24;
    private const int SUBMIT_BUDGET_MS = 8;
    private const string USED = "[gpu] matched a prelinked effect";
    private static readonly ConcurrentDictionary<uint, uint> SOURCES = new();
    private static readonly Queue<(uint Origin, ShaderPair Pair, uint Id)> CANDIDATES = new();
    private static readonly Dictionary<string, (uint Id, long Frame)> PREDICTED = new();
    private static volatile bool _predict;
    private static uint _linking;

    private static bool _ParallelCompile()
    {
        const uint extensions = 0x1F03, count = 0x821D;
        const string entry = "glGetStringi", extension = "GL_ARB_parallel_shader_compile";
        const int start = 0;
        var getString = (delegate* unmanaged<uint, uint, byte*>)SDL_GL_GetProcAddress(entry);
        if (getString == null) return false;

        int size;
        GetIntegerv(count, &size);
        return size > start && Enumerable.Range(start, size).Any(index =>
            Marshal.PtrToStringUTF8((nint)getString(extensions, (uint)index)) == extension);
    }

    internal static void InitializePredictions(bool enabled)
    {
        _predict = false;
        _linking = INVALID_HANDLE;
        SOURCES.Clear();
        CANDIDATES.Clear();
        PREDICTED.Clear();
        _predict = enabled && Runtime.Image != null && ShaderDump.Dir == null && !M.CHECKED;
    }

    internal static void RecordPixelSource(uint program, uint source)
    {
        if (!_predict || source < Runtime.DEFAULT_HEAP_START || source >= Runtime.DEFAULT_HEAP_END) return;

        if (SOURCES.Count >= MAX_SOURCES) SOURCES.Clear();
        SOURCES[program] = source;
    }

    internal static void Predict(uint program, ShaderPair pair, uint id)
    {
        if (!_predict || !SOURCES.TryRemove(program, out var source)) return;

        if (Vulkan.Requested) Vulkan.ObserveMesh(source, pair);
        if (CANDIDATES.Count >= MAX_PENDING || !GfdVariants.Eligible(pair)) return;

        CANDIDATES.Enqueue((source, pair, id));
    }

    internal static void AdvanceLookahead()
    {
        if (CANDIDATES.Count == 0) return;

        if (_linking != INVALID_HANDLE)
        {
            int completed;
            GetProgramiv(_linking, COMPLETION_STATUS, &completed);
            if (completed == 0) return;

            _linking = INVALID_HANDLE;
        }

        var (origin, pair, program) = CANDIDATES.Dequeue();
        uint start = Math.Max(Runtime.DEFAULT_HEAP_START, origin - SEARCH_BYTES);
        uint end = Math.Min(Runtime.DEFAULT_HEAP_END, origin + SEARCH_BYTES);
        var alternative = GfdVariants.Nearest(M.Span(start, (int)(end - start)), (int)(origin - start), pair);
        if (alternative == null) return;

        pair.PsCode = alternative;
        try
        {
            var (vs, ps, vertex, pixel) = ShaderDecompiler.Translate(pair);
            if (vertex.Unsupported.Length > 0 || pixel.Unsupported.Length > 0) return;

            if (Vulkan.Requested)
            {
                Vulkan.Predict(program, vertex, pixel, ps);
                return;
            }

            var key = _cache!.Key(vs, ps);
            if (PROGRAMS.ContainsKey(key) || PREDICTED.ContainsKey(key) || File.Exists(key) ||
                _cache.LegacyKey(vs, ps) is { } legacy && File.Exists(legacy)) return;

            _SubmitPrediction(key, vs, ps);
        }
        catch (Exception e) { Log.Write(string.Format(FAILED_PREDICTION, e.Message)); }
    }

    private static void _SubmitPrediction(string key, string vs, string ps)
    {
        if (PREDICTED.Count >= MAX_RETAINED)
        {
            var oldest = PREDICTED.MinBy(entry => entry.Value.Frame);
            PREDICTED.Remove(oldest.Key);
            DeleteProgram(oldest.Value.Id);
        }

        var startTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        var id = CreateProgram();
        if (id == INVALID_HANDLE) return;

        ProgramParameteri(id, RETRIEVABLE, ENABLE_HINT);
        var v = _StartShader(VERTEX_SHADER, vs);
        var f = _StartShader(FRAGMENT_SHADER, ps);
        if (v == INVALID_HANDLE || f == INVALID_HANDLE)
        {
            if (v != INVALID_HANDLE) DeleteShader(v);
            if (f != INVALID_HANDLE) DeleteShader(f);
            DeleteProgram(id);
            return;
        }

        AttachShader(id, v);
        AttachShader(id, f);
        LinkProgram(id);
        DeleteShader(v);
        DeleteShader(f);
        PREDICTED.Add(key, (id, Surfaces.Frame));
        _linking = id;
        if (System.Diagnostics.Stopwatch.GetElapsedTime(startTicks).TotalMilliseconds <= SUBMIT_BUDGET_MS) return;

        _predict = false;
        CANDIDATES.Clear();
    }

    private static uint? _UsePrediction(string path)
    {
        if (!PREDICTED.Remove(path, out var predicted)) return null;

        var id = predicted.Id;

        if (_linking == id) _linking = INVALID_HANDLE;
        int linked;
        GetProgramiv(id, LINK_STATUS, &linked);
        if (linked == 0)
        {
            DeleteProgram(id);
            return null;
        }

        _SaveProgram(id, path);
        Log.Write(USED);
        return id;
    }
}
