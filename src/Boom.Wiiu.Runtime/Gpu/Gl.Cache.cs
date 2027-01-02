namespace Boom.Wiiu.Gpu;

internal static unsafe partial class Gl
{
    private const uint FORMAT_COUNT = 0x87FE, BINARY_LENGTH = 0x8741, RETRIEVABLE = 0x8257;
    private const int ENABLE_HINT = 1;
    internal static delegate* unmanaged<uint, int*, void> GetIntegerv;
    internal static delegate* unmanaged<uint, uint, int, void> ProgramParameteri;
    internal static delegate* unmanaged<uint, int, int*, uint*, byte*, void> GetProgramBinary;
    internal static delegate* unmanaged<uint, uint, byte*, int, void> ProgramBinary;
    internal static delegate* unmanaged<uint, void> DeleteProgram;
    private static ProgramCache? _cache;
    private static ProgramCache.RestoredPrograms? _restored;
    private static readonly Dictionary<string, uint> PROGRAMS = new();

    internal static void InitializeCache(string driver)
    {
        const string nvidia = "NVIDIA";
        _restored = OperatingSystem.IsWindows() && driver.Contains(nvidia, StringComparison.OrdinalIgnoreCase) ? new() : null;
        PROGRAMS.Clear();
        _cache = null;
        GetIntegerv = (delegate* unmanaged<uint, int*, void>)_LoadEntry(nameof(GetIntegerv));
        DeleteProgram = (delegate* unmanaged<uint, void>)_LoadEntry(nameof(DeleteProgram));
        int formats;
        GetIntegerv(FORMAT_COUNT, &formats);
        InitializePredictions(formats > 0 && _ParallelCompile());
        if (formats <= 0) return;

        ProgramParameteri = (delegate* unmanaged<uint, uint, int, void>)_LoadEntry(nameof(ProgramParameteri));
        GetProgramBinary = (delegate* unmanaged<uint, int, int*, uint*, byte*, void>)_LoadEntry(nameof(GetProgramBinary));
        ProgramBinary = (delegate* unmanaged<uint, uint, byte*, int, void>)_LoadEntry(nameof(ProgramBinary));
        const string work = "__work__", game = "rol", cache = "gl-programs";
        var path = Path.Combine(AppContext.BaseDirectory, work, game, cache);
        _cache = new(path, driver, fullGame: Runtime.Image != null);
    }

    internal static uint Restore(string vs, string ps, out string? path)
    {
        path = _cache?.Key(vs, ps);
        if (path == null) return INVALID_HANDLE;

        var id = _UsePrediction(path) ?? _LoadProgram(path);
        var used = path;
        if (id == INVALID_HANDLE && _cache?.LegacyKey(vs, ps) is { } legacy)
        {
            id = _LoadProgram(legacy);
            if (id != INVALID_HANDLE) used = legacy;
        }

        if (Runtime.Coop?.Excavating == true) _restored?.Used(id);
        _cache?.RecordUse(used);
        return id;
    }

    internal static void WarmNextProgram()
    {
        if (_restored?.PreferBinaries(Runtime.Coop?.Excavating == true) == true) CANDIDATES.Clear();
        else AdvanceLookahead();

        _cache?.FinishStartup();
        if (_cache == null || !_cache.Pending.TryDequeue(out var path)) return;

        _LoadProgram(path);
    }

    private static uint _LoadProgram(string path)
    {
        if (PROGRAMS.TryGetValue(path, out var loaded)) return loaded;

        if (ProgramCache.Read(path, out var format) is not { } binary) return INVALID_HANDLE;

        var id = CreateProgram();
        fixed (byte* bytes = binary) ProgramBinary(id, format, bytes, binary.Length);
        int linked;
        GetProgramiv(id, LINK_STATUS, &linked);
        if (linked != 0)
        {
            _restored?.Loaded(id);
            return PROGRAMS[path] = id;
        }

        DeleteProgram(id);
        return INVALID_HANDLE;
    }

    internal static uint LinkCached(uint vs, uint fs, string? path, out string log)
    {
        if (path == null) return Link(vs, fs, out log);

        var program = CreateProgram();
        if (program == INVALID_HANDLE) return Link(vs, fs, out log);

        ProgramParameteri(program, RETRIEVABLE, ENABLE_HINT);
        var linked = Link(vs, fs, out log, program);
        if (linked == INVALID_HANDLE) DeleteProgram(program);
        else _SaveProgram(program, path);
        return linked;
    }

    private static void _SaveProgram(uint program, string path)
    {
        PROGRAMS[path] = program;
        int size;
        GetProgramiv(program, BINARY_LENGTH, &size);
        if (size is <= 0 or > ProgramCache.LIMIT) return;

        var binary = new byte[size];
        uint format;
        int written;
        fixed (byte* bytes = binary) GetProgramBinary(program, size, &written, &format, bytes);
        if (written != size) return;

        _cache!.Write(path, format, binary);
    }
}
