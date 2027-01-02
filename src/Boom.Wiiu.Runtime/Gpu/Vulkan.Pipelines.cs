using System.Runtime.InteropServices;
using System.Text;

namespace Boom.Wiiu.Gpu;

internal static unsafe partial class Vulkan
{
    private const string DRIVER = "boomDriverVersion", OPEN_CACHE = "boomOpenCache", READ_CACHE = "boomReadCache";
    private const string COUNT = "boomPipelineCount";
    private const string STAGE = "boomStageVariant", COMPILE = "boomCompileVariant", PUBLISH = "boomPublishVariant";
    private const string HITS = "boomVariantHits", MATCH = "[gpu] matched a precompiled Vulkan pipeline ({0} total)";
    private const string LOADED = "[gpu] loaded Vulkan pipeline cache ({0} bytes)";
    private const string APPLICATION = "BoomRecompiled";
    private const string WORK = "__work__", GAME = "rol", CACHE_FILE = "pipelines.v1.vkcache";
    private const int SAVE_INTERVAL = 600;
    private const uint EMPTY_CACHE = 0, NO_MATCHES = 0;
    private const int NO_BYTES = 0;
    private static delegate* unmanaged<byte*, uint, uint> _readCache;
    private static delegate* unmanaged<uint, byte*, int, int*, int, uint> _stage;
    private static delegate* unmanaged<void> _compile, _publish;
    private static delegate* unmanaged<uint> _hits, _count;
    private static Task? _worker, _saving;
    private static uint _driver, _matches;
    private static string? _cachePath;
    private static uint _savedPipelines;

    private static void _OpenPipelines()
    {
        _matches = NO_MATCHES;
        _savedPipelines = EMPTY_CACHE;
        if (NativeLibrary.TryGetExport(_library, STAGE, out var stage) &&
            NativeLibrary.TryGetExport(_library, COMPILE, out var compile) &&
            NativeLibrary.TryGetExport(_library, PUBLISH, out var publish) &&
            NativeLibrary.TryGetExport(_library, HITS, out var hits))
        {
            _stage = (delegate* unmanaged<uint, byte*, int, int*, int, uint>)stage;
            _compile = (delegate* unmanaged<void>)compile;
            _publish = (delegate* unmanaged<void>)publish;
            _hits = (delegate* unmanaged<uint>)hits;
        }

        Gl.InitializePredictions(_stage != null);
        if (!NativeLibrary.TryGetExport(_library, DRIVER, out var driver) ||
            !NativeLibrary.TryGetExport(_library, OPEN_CACHE, out var open) ||
            !NativeLibrary.TryGetExport(_library, READ_CACHE, out var read) ||
            !NativeLibrary.TryGetExport(_library, COUNT, out var count)) return;

        _driver = ((delegate* unmanaged<uint>)driver)();
        _count = (delegate* unmanaged<uint>)count;
        _readCache = (delegate* unmanaged<byte*, uint, uint>)read;
        var local = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS() || OperatingSystem.IsMacOS();
        var root = local ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) : AppContext.BaseDirectory;
        if (!string.IsNullOrEmpty(root))
        {
            try
            {
                var directory = Directory.CreateDirectory(Path.Combine(local ? Path.Combine(root, APPLICATION) : root, WORK, GAME));
                _cachePath = Path.Combine(directory.FullName, CACHE_FILE);
                _OpenStages(directory.FullName);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException) { }
        }

        var data = _cachePath == null ? null : ProgramCache.ReadPipelines(_cachePath, _driver);
        fixed (byte* bytes = data)
        {
            var loaded = ((delegate* unmanaged<byte*, uint, uint>)open)(bytes, (uint)(data?.Length ?? NO_BYTES));
            if (loaded > EMPTY_CACHE) Log.Write(string.Format(LOADED, loaded));
        }
    }

    private static void _SavePipelines()
    {
        if (_cachePath is not { } path || _saving is { IsCompleted: false } || _savedPipelines == _count()) return;

        _savedPipelines = _count();
        var size = _readCache(null, EMPTY_CACHE);
        if (size is EMPTY_CACHE or > ProgramCache.PIPELINE_LIMIT) return;

        var data = new byte[size];
        fixed (byte* bytes = data)
            if (_readCache(bytes, size) != size) return;

        var driver = _driver;
        _saving = Task.Run(() => ProgramCache.Store(path, driver, data));
    }

    internal static void Predict(uint id, ShaderDecompiler.StageInfo vertex, ShaderDecompiler.StageInfo pixel, string source)
    {
        var bindings = new List<int>();
        _Bindings(vertex, pixel, (stage, slot, kind) =>
        {
            bindings.Add(stage);
            bindings.Add(slot);
            bindings.Add(kind);
        });

        var utf8 = Encoding.UTF8.GetBytes(source);
        fixed (byte* text = utf8)
        fixed (int* words = CollectionsMarshal.AsSpan(bindings))
            if (_stage(id, text, utf8.Length, words, bindings.Count) == 0) return;

        _worker = Task.Run(() => _compile());
    }

    internal static void WarmNextPipeline()
    {
        if (MeshPreparation.BATCH_ENABLED) _meshes?.Advance();
        if (_worker is { IsCompleted: false }) return;

        if (_worker != null)
        {
            _worker.GetAwaiter().GetResult();
            _worker = null;
            _publish();
        }

        var matches = _hits == null ? NO_MATCHES : _hits();
        if (_matches != matches)
        {
            _matches = matches;
            Log.Write(string.Format(MATCH, matches));
        }

        if (Surfaces.Frame % SAVE_INTERVAL == 0) _SavePipelines();
        Gl.AdvanceLookahead();
        if (MeshPreparation.BATCH_ENABLED || _worker != null) return;

        _meshes?.Advance();
    }

    private static void _ClosePipelines()
    {
        _worker?.GetAwaiter().GetResult();
        _worker = null;
        _saving?.GetAwaiter().GetResult();
        _SavePipelines();
        _saving?.GetAwaiter().GetResult();
        _saving = null;
        _stage = null;
        _hits = _count = null;
        _meshes?.Worker.Clear();
        _meshes = null;
        Gl.CachedStage = null;
        STAGE_WRITES.Flush();
        _cachePath = null;
    }
}
