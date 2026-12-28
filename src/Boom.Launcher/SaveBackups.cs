using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Boom.Launcher;

internal sealed partial class Library
{
    internal string SaveFolder(Game game, int version) => Path.Combine(_RunDirectory(game, version), SaveBackups.FOLDER);
    internal SaveBackups Backups(Game game, int version) => new(work, _RunDirectory(game, version), game);
}

internal sealed class SaveBackup(string id, DateTime savedAt, int fileCount, bool current)
{
    internal string Id => id;
    internal DateTime SavedAt => savedAt;
    internal int FileCount => fileCount;
    internal bool Current => current;
}

internal sealed class SaveBackups(string work, string run, Game game)
{
    internal const string FOLDER = "save";
    private const string HISTORY = "backups", MARKER = "save.formatted", FORMATTED = "formatted";
    private const string LOCK = ".saves.lock", EXTENSION = ".bak", PATTERN = "*.bak", TICKS = "D19";
    private const string BUSY = "Save data is busy or inaccessible. Close other game windows and try again.";
    private const string FAILED = "Could not back up save data. Check free space and file permissions.";
    private const string UNAVAILABLE = "Cannot read save data or backups.";
    private const string DAMAGED = "A damaged backup was skipped.";
    private const string RESTORE_FAILED = "Cannot restore this backup. Check save files and permissions.";
    private const string RECOVERY = "Restore interrupted. Restore the newest backup before playing.";
    private const int KEEP = 5, MAX_BYTES = 4 * 1024 * 1024, HEADER_ALLOWANCE = 128;
    private const int STAMP_LENGTH = 19, HASH_LENGTH = SHA256.HashSizeInBytes * 2;
    private const char SEPARATOR = '-';
    private const string FORMAT = "BoomSave1/", SLASH = "/", FIRST = "game_01.sav", SECOND = "game_02.sav", THIRD = "game_03.sav";
    private const string CARD = "game_save.dat";

    private readonly string _history = Path.Combine(run, HISTORY), _folder = Path.Combine(run, FOLDER);
    private readonly string _marker = Path.Combine(run, MARKER);
    private readonly string[] _slots = game.WiiU ? [FIRST, SECOND, THIRD] : [CARD];
    private readonly byte[] _header = Encoding.UTF8.GetBytes(FORMAT + game.Id + SLASH + Path.GetFileName(run) + SLASH);

    internal string? Error { get; private set; }

    internal string Play(Func<string> launch)
    {
        using var lease = _Lock();
        if (lease == null) return BUSY;

        var before = _Capture();
        var result = launch();
        if (result.Length != 0) return result;

        return _Capture() && before ? string.Empty : FAILED;
    }

    internal SaveBackup[] List()
    {
        Error = null;
        try
        {
            _CheckFolders();
            var current = _ReadSlots();
            var formatted = game.WiiU || _Exists(_marker);
            return _Entries().Select(entry =>
            {
                try
                {
                    var data = _Load(entry.Id);
                    var same = formatted && _Same(current, data);
                    return new SaveBackup(entry.Id, entry.Time.ToLocalTime(), data.Count(bytes => bytes.Length != 0), same);
                }
                catch (Exception ex) when (_StorageError(ex)) { Error = DAMAGED; return null; }
            }).OfType<SaveBackup>().Take(KEEP).ToArray();
        }
        catch (Exception ex) when (_StorageError(ex)) { Error = UNAVAILABLE; return []; }
    }

    internal string? Restore(SaveBackup item)
    {
        using var lease = _Lock();
        if (lease == null) return BUSY;

        try
        {
            var entry = _Entries().FirstOrDefault(entry => entry.Id == item.Id);
            if (entry.Id == null) return RESTORE_FAILED;

            var target = _Load(entry.Id);
            var original = _ReadSlots();
            var needsMarker = !game.WiiU && !_Exists(_marker);
            if (!needsMarker && _Same(original, target)) return null;

            _Store(original, item.Id);
            Directory.CreateDirectory(_folder);
            var applied = new Stack<int>();
            try
            {
                Array.ForEach(Enumerable.Range(0, _slots.Length).ToArray(), index =>
                {
                    if (target[index].AsSpan().SequenceEqual(original[index])) return;

                    _Apply(index, target[index]);
                    applied.Push(index);
                });
                if (needsMarker) _Write(_marker, Encoding.UTF8.GetBytes(FORMATTED));
                return null;
            }
            catch (Exception ex) when (_StorageError(ex))
            {
                var recovered = true;
                Array.ForEach(applied.ToArray(), index =>
                {
                    try { _Apply(index, original[index]); }
                    catch (Exception failure) when (_StorageError(failure)) { recovered = false; }
                });
                return recovered ? RESTORE_FAILED : RECOVERY;
            }
        }
        catch (Exception ex) when (_StorageError(ex)) { return RESTORE_FAILED; }
    }

    private static bool _StorageError(Exception ex) => ex is IOException or UnauthorizedAccessException or InvalidDataException;

    private FileStream? _Lock()
    {
        try
        {
            _CheckFolders();
            Directory.CreateDirectory(run);
            var path = Path.Combine(run, LOCK);
            _Exists(path);
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (Exception ex) when (_StorageError(ex)) { return null; }
    }

    private void _CheckFolders()
    {
        _Exists(work, true);
        _Exists(Path.Combine(work, game.Id), true);
        _Exists(run, true);
        _Exists(_folder, true);
        if (game.WiiU) return;

        _Exists(_marker);
    }

    private static bool _Exists(string path, bool directory = false)
    {
        try
        {
            var flags = File.GetAttributes(path);
            if (flags.HasFlag(FileAttributes.ReparsePoint) || flags.HasFlag(FileAttributes.Directory) != directory)
                throw new IOException(UNAVAILABLE);

            return true;
        }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    private static bool _Same(byte[][] left, byte[][] right) =>
        left.Zip(right).All(pair => pair.First.AsSpan().SequenceEqual(pair.Second));

    private byte[][] _ReadSlots() => _slots.Select(name =>
    {
        var path = Path.Combine(_folder, name);
        return _Exists(path) ? _Read(path, MAX_BYTES) : Array.Empty<byte>();
    }).ToArray();

    private static byte[] _Read(string path, int limit)
    {
        using var file = File.OpenRead(path);
        if (file.Length <= 0 || file.Length > limit) throw new InvalidDataException(DAMAGED);

        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }

    private void _Apply(int index, byte[] bytes)
    {
        var path = Path.Combine(_folder, _slots[index]);
        if (bytes.Length > 0) _Write(path, bytes);
        else File.Delete(path);
    }

    private static void _Write(string path, byte[] data)
    {
        var temp = Path.Combine(Path.GetDirectoryName(path)!, Path.GetRandomFileName());
        var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (file)
            {
                file.Write(data);
                file.Flush(true);
            }

            File.Move(temp, path, true);
        }
        catch { File.Delete(temp); throw; }
    }

    private IEnumerable<(string Id, DateTime Time)> _Entries()
    {
        if (!_Exists(_history, true)) return [];

        return Directory.EnumerateFiles(_history, PATTERN)
            .Select(path => Path.GetFileNameWithoutExtension(path))
            .Where(id => id.Length == STAMP_LENGTH + 1 + HASH_LENGTH && id[STAMP_LENGTH] == SEPARATOR &&
                id[(STAMP_LENGTH + 1)..].All(char.IsAsciiHexDigitUpper) &&
                long.TryParse(id[..STAMP_LENGTH], NumberStyles.None, CultureInfo.InvariantCulture, out var stamp) &&
                stamp > 0 && stamp < DateTime.MaxValue.Ticks)
            .OrderDescending(StringComparer.Ordinal)
            .Select(id => (id, new DateTime(long.Parse(id[..STAMP_LENGTH], CultureInfo.InvariantCulture), DateTimeKind.Utc)));
    }

    private bool _Capture()
    {
        try
        {
            _CheckFolders();
            _Store(_ReadSlots());
            return true;
        }
        catch (Exception ex) when (_StorageError(ex)) { return false; }
    }

    private void _Store(byte[][] slots, string? restoring = null)
    {
        if (slots.All(bytes => bytes.Length == 0)) return;

        var entries = _Entries().ToArray();
        var latest = entries.FirstOrDefault();
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        writer.Write(_header);
        Array.ForEach(slots, bytes =>
        {
            writer.Write(bytes.Length);
            writer.Write(bytes);
        });
        var data = output.ToArray();
        var digest = Convert.ToHexString(SHA256.HashData(data));
        var existing = entries.FirstOrDefault(entry => entry.Id.EndsWith(digest, StringComparison.Ordinal));
        if (existing.Id != null && _Same(_Load(existing.Id), slots) && (restoring == null || existing == latest)) return;

        var stamp = Math.Max(DateTime.UtcNow.Ticks, latest.Time.Ticks + 1);
        var name = stamp.ToString(TICKS, CultureInfo.InvariantCulture) + SEPARATOR + digest + EXTENSION;
        Directory.CreateDirectory(_history);
        if (existing.Id != null)
        {
            File.Move(Path.Combine(_history, existing.Id + EXTENSION), Path.Combine(_history, name));
            return;
        }

        _Write(Path.Combine(_history, name), data);
        var trim = entries.Where(entry => entry.Id != restoring).Reverse().Take(entries.Length + 1 - KEEP);
        Array.ForEach(trim.ToArray(), entry =>
        {
            var path = Path.Combine(_history, entry.Id + EXTENSION);
            if (_Exists(path)) File.Delete(path);
        });
    }

    private byte[][] _Load(string id)
    {
        var path = Path.Combine(_history, id + EXTENSION);
        if (!_Exists(path)) throw new InvalidDataException(DAMAGED);

        var data = _Read(path, _slots.Length * MAX_BYTES + HEADER_ALLOWANCE);
        if (!id.EndsWith(Convert.ToHexString(SHA256.HashData(data)), StringComparison.Ordinal) ||
            !data.AsSpan().StartsWith(_header)) throw new InvalidDataException(DAMAGED);

        using var stream = new MemoryStream(data, _header.Length, data.Length - _header.Length);
        using var reader = new BinaryReader(stream);
        var slots = _slots.Select(_ =>
        {
            var length = reader.ReadInt32();
            if (length < 0 || length > MAX_BYTES || length > stream.Length - stream.Position)
                throw new InvalidDataException(DAMAGED);

            return reader.ReadBytes(length);
        }).ToArray();
        if (stream.Position != stream.Length || slots.All(bytes => bytes.Length == 0)) throw new InvalidDataException(DAMAGED);

        return slots;
    }
}
