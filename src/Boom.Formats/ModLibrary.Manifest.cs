using System.Text.Json;

namespace Boom.Formats;

public sealed partial class ModLibrary
{
    private const int MAX_DEPTH = 32, MAX_FILES = 16384, MAX_MANIFEST = 65536, MAX_TEXT = 256;
    private const string MANIFEST = "mod.json", NAME = "name", GAME = "game", AUTHOR = "author";
    private const string DESCRIPTION = "description", VERSION = "version";
    private const string INVALID = "Check mod.json and the game ID.", EMPTY = "No replacement files found.";
    private const string UNSAFE = "Unsafe or duplicate file name in mod.";
    private const string LIMIT = "Mod exceeds the file or folder limit.";
    private const char SLASH = '/', SPACE = ' ';
    private static readonly char[] INVALID_CHARS = "<>:\"/\\|?*".ToCharArray();
    private static readonly string[] DEVICES = ["CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5",
        "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"];

    private static bool _Safe(string part) =>
        part.Length > NONE && !part.EndsWith(DOT) && !part.EndsWith(SPACE) && part.IndexOfAny(INVALID_CHARS) < FIRST
        && !part.Any(char.IsControl) && !DEVICES.Contains(part.Split(DOT)[FIRST].TrimEnd(), PATHS);

    private static void _Check(string path)
    {
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException(UNSAFE);
    }

    private static string _Text(JsonElement json, string key)
    {
        if (!json.TryGetProperty(key, out var value)) return string.Empty;

        if (value.ValueKind != JsonValueKind.String) throw new InvalidDataException(INVALID);

        var text = value.GetString()!.Trim();
        if (text.Length > MAX_TEXT || text.Any(char.IsControl)) throw new InvalidDataException(INVALID);

        return text;
    }

    private ModEntry _Manifest(string folder, bool enabled)
    {
        var path = Path.Combine(folder, MANIFEST);
        if (!File.Exists(path)) throw new InvalidDataException(INVALID);

        _Check(path);
        if (new FileInfo(path).Length > MAX_MANIFEST) throw new InvalidDataException(INVALID);

        try
        {
            using var data = JsonDocument.Parse(File.ReadAllText(path));
            var json = data.RootElement;
            if (json.ValueKind != JsonValueKind.Object || _Text(json, GAME) != gameId ||
                string.IsNullOrWhiteSpace(_Text(json, NAME))) throw new InvalidDataException(INVALID);

            return new ModEntry(Path.GetFileName(folder), _Text(json, NAME), _Text(json, AUTHOR), _Text(json, VERSION),
                _Text(json, DESCRIPTION), enabled, NONE, [], null);
        }
        catch (JsonException ex) { throw new InvalidDataException(INVALID, ex); }
    }

    private Pack _Read(DirectoryInfo folder, bool enabled)
    {
        _Check(folder.FullName);
        var entry = _Manifest(folder.FullName, enabled);
        var volume = new DirectoryInfo(Path.Combine(folder.FullName, Volume));
        if (!volume.Exists) throw new InvalidDataException(EMPTY);

        var files = new Dictionary<string, string>(PATHS);
        _Collect(volume, Volume, files, MAX_DEPTH);
        if (files.Count == NONE) throw new InvalidDataException(EMPTY);

        if (gameId == LYRIC)
        {
            Wiiu.MaterialOverride.Collect(files);
            Wiiu.StreamOverrides.Validate(files);
        }

        return new Pack(entry with { FileCount = files.Count }, files);
    }

    private static void _Collect(DirectoryInfo dir, string prefix, Dictionary<string, string> files, int depth)
    {
        if (depth <= NONE) throw new InvalidDataException(LIMIT);

        _Check(dir.FullName);
        Array.ForEach(dir.GetFileSystemInfos(), item =>
        {
            if (!_Safe(item.Name) || item.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException(UNSAFE);

            var name = prefix + SLASH + item.Name;
            if (item is DirectoryInfo sub) _Collect(sub, name, files, depth - SINGLE);
            else if (files.Count >= MAX_FILES) throw new InvalidDataException(LIMIT);
            else if (!files.TryAdd(name, item.FullName)) throw new InvalidDataException(UNSAFE);
        });
    }
}
