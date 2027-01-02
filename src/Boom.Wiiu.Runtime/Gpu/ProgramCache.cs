using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Boom.Wiiu.Gpu;

internal sealed class ProgramCache
{
    internal sealed class RestoredPrograms
    {
        private readonly HashSet<uint> _loaded = [];
        private bool _warm;

        internal void Loaded(uint program) => _loaded.Add(program);

        internal void Used(uint program) => _warm = _warm || _loaded.Contains(program);

        internal bool PreferBinaries(bool excavating)
        {
            if (!excavating) _warm = false;
            return _warm;
        }
    }

    private const string EXTENSION = ".glbin", TEMP = ".tmp", DELIMITER = "\0", DOT = ".";
    private const string CRLF = "\r\n", LF = "\n";
    private const string STAGE_EXTENSION = ".spvcache", ALL_FILES = "*";
    private readonly string _extension;
    private const int START = 0, DIGEST = SHA256.HashSizeInBytes, HEADER = DIGEST + sizeof(uint);
    private const long BUDGET = 256L * 1024 * 1024;
    internal const int PIPELINE_LIMIT = 32 * 1024 * 1024;
    internal const int LIMIT = 4 * 1024 * 1024;
    private const int PRELOAD_COUNT = 160;
    private const long PRELOAD_BYTES = 12L * 1024 * 1024;
    private const int GAME_COUNT = 512;
    private const long GAME_BYTES = 32L * 1024 * 1024;
    private const string STARTUP = "startup.keys";
    private const uint VERSION = 1;
    private const int MIN_KEYS = 64, MAX_KEYS = 192, QUIET_FRAMES = 30;
    private const long STARTUP_BYTES = 12L * 1024 * 1024;
    private readonly List<string> _keys = new();
    private bool _collect;
    private int _quiet;
    private readonly string _directory;
    internal Queue<string> Pending { get; } = new();
    private long _remaining;

    internal ProgramCache(string directory, string driver, bool fullGame = false, bool stages = false)
    {
        _extension = stages ? STAGE_EXTENSION : EXTENSION;
        _directory = Path.Combine(directory, _Hash(driver));
        try
        {
            var cache = Directory.CreateDirectory(_directory);
            var entries = cache.GetFiles(ALL_FILES + _extension);
            _remaining = BUDGET - entries.Sum(file => file.Length);
            if (stages) return;

            var budget = fullGame ? GAME_BYTES : PRELOAD_BYTES;
            var count = fullGame ? GAME_COUNT : PRELOAD_COUNT;
            var newest = entries.OrderByDescending(file => file.LastWriteTimeUtc).ToArray();
            _collect = fullGame;
            var ordered = fullGame ? _Startup(newest).Union(newest) : newest;
            ordered.Take(count).ToList().ForEach(entry =>
            {
                if (entry.Length > budget) return;

                budget -= entry.Length;
                Pending.Enqueue(entry.FullName);
            });
        }
        catch (Exception e) when (_Unavailable(e)) { }
    }

    private IEnumerable<FileInfo> _Startup(FileInfo[] driverFiles)
    {
        var bytes = Read(Path.Combine(_directory, STARTUP), out var version, MAX_KEYS * DIGEST);
        if (bytes == null || version != VERSION || bytes.Length % DIGEST != START) return [];

        var budget = STARTUP_BYTES;
        var startup = new List<FileInfo>();
        bytes.Chunk(DIGEST).Join(driverFiles, key => Convert.ToHexString(key) + EXTENSION, file => file.Name,
            (_, file) => file).Distinct().ToList().ForEach(entry =>
        {
            if (entry.Length > budget) return;

            budget -= entry.Length;
            startup.Add(entry);
        });
        return startup;
    }

    internal void RecordUse(string path)
    {
        if (!_collect || _keys.Count >= MAX_KEYS || _keys.Contains(path)) return;

        _keys.Add(path);
        _quiet = START;
    }

    internal void FinishStartup()
    {
        if (!_collect || _keys.Count < MIN_KEYS || ++_quiet < QUIET_FRAMES) return;

        _collect = false;
        var bytes = _keys.SelectMany(path => Convert.FromHexString(Path.GetFileNameWithoutExtension(path))).ToArray();
        Store(Path.Combine(_directory, STARTUP), VERSION, bytes);
    }

    private static string _Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private string _Path(string source) => Path.Combine(_directory, _Hash(source) + _extension);

    internal string Key(string vertex, string pixel) =>
        _Path((vertex + DELIMITER + pixel).Replace(CRLF, LF, StringComparison.Ordinal));

    internal string? LegacyKey(string vertex, string pixel) =>
        vertex.Contains(CRLF, StringComparison.Ordinal) || pixel.Contains(CRLF, StringComparison.Ordinal)
            ? _Path(vertex + DELIMITER + pixel)
            : null;

    private static byte[] _Checksum(string path, ReadOnlySpan<byte> bytes)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes(Path.GetFileName(path)));
        hash.AppendData(bytes);
        return hash.GetHashAndReset();
    }

    private static bool _Unavailable(Exception e) => e is IOException or UnauthorizedAccessException or NotSupportedException;

    internal static byte[]? ReadPipelines(string path, uint driver)
    {
        var data = Read(path, out var version, PIPELINE_LIMIT);
        return version == driver ? data : null;
    }

    internal static byte[]? Read(string path, out uint format, int limit = LIMIT)
    {
        const uint noFormat = 0;
        format = noFormat;
        try
        {
            if (!File.Exists(path)) return null;

            using var input = File.OpenRead(path);
            if (input.Length <= HEADER || input.Length > HEADER + limit) return null;

            var bytes = new byte[input.Length];
            input.ReadExactly(bytes);
            var hash = _Checksum(path, bytes.AsSpan(DIGEST));
            if (!hash.AsSpan().SequenceEqual(bytes.AsSpan(START, DIGEST))) return null;

            format = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(DIGEST));
            return bytes[HEADER..];
        }
        catch (Exception e) when (_Unavailable(e)) { return null; }
    }

    internal void Write(string path, uint format, byte[] binary)
    {
        if (binary.Length is <= 0 or > LIMIT || _remaining < HEADER + binary.Length) return;

        if (!Store(path, format, binary)) return;

        _remaining -= HEADER + binary.Length;
    }

    internal static bool Store(string path, uint format, byte[] binary)
    {
        if (binary.Length is <= 0 or > PIPELINE_LIMIT) return false;

        var temp = path + DOT + Guid.NewGuid().ToString() + TEMP;
        try
        {
            var bytes = new byte[HEADER + binary.Length];
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(DIGEST), format);
            binary.CopyTo(bytes, HEADER);
            _Checksum(path, bytes.AsSpan(DIGEST)).CopyTo(bytes, START);
            try
            {
                File.WriteAllBytes(temp, bytes);
                File.Move(temp, path, overwrite: true);
                return true;
            }
            catch (Exception e) when (_Unavailable(e)) { File.Delete(temp); }
        }
        catch (Exception e) when (_Unavailable(e)) { }

        return false;
    }
}
