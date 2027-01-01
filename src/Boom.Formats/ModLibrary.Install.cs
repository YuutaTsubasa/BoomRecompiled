using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace Boom.Formats;

public sealed partial class ModLibrary
{
    private const string ZIP = ".zip", FIRST_LOAD = "first_load.wiiu.stream", CRYTEK = "Sonic_Crytek";
    private const string UNSUPPORTED = "Choose a mod ZIP or a supported Rise of Lyric .wiiu.stream file.";
    private const string BAD_ZIP = "Use mod.json and a matching content or romfs folder.";
    private const string ALREADY = "This mod is already installed with the same files.";
    private const string FALLBACK = "First Load", SEPARATOR = " - ";
    public const string MUSIC_CUE = "music.acb", MUSIC_BANK = "music.awb";
    private const string TITLE_MUSIC = "Title Music";
    private static readonly byte[] CUE_MAGIC = "@UTF"u8.ToArray(), BANK_MAGIC = "AFS2"u8.ToArray();
    private const string SOUNDS = CONTENT + "/" + CRYTEK + "/Sounds/";
    private const int MAX_ID = 80, MAX_PARTS = MAX_DEPTH + 2, BUFFER = 81920, END = -1;
    private const long MAX_EXPANDED = 4L * 1024 * 1024 * 1024;

    public string Install(string file)
    {
        var archive = file.EndsWith(ZIP, IGNORE_CASE);
        if (!archive && !_LyricStream(file)) throw new InvalidDataException(UNSUPPORTED);

        return _Install(stage =>
        {
            if (archive) _Unpack(file, stage);
            else
            {
                using var source = File.OpenRead(file);
                _InstallStream(stage, source, source.Length, Path.GetFileName(file), FALLBACK);
            }
        });
    }

    public (string? Cue, string? Bank) MusicFiles()
    {
        var files = Resolve();
        return (files.GetValueOrDefault(SOUNDS + MUSIC_CUE), files.GetValueOrDefault(SOUNDS + MUSIC_BANK));
    }

    public string InstallMusic(string name, byte[] cue, byte[] bank)
    {
        if (gameId != LYRIC || !cue.AsSpan().StartsWith(CUE_MAGIC) || !bank.AsSpan().StartsWith(BANK_MAGIC))
            throw new InvalidDataException("Expected Rise of Lyric music.acb and music.awb.");

        return _Install(stage =>
        {
            _WriteManifest(stage, TITLE_MUSIC + SEPARATOR + name);
            var sounds = Directory.CreateDirectory(Path.Combine(stage, SOUNDS));
            File.WriteAllBytes(Path.Combine(sounds.FullName, MUSIC_CUE), cue);
            File.WriteAllBytes(Path.Combine(sounds.FullName, MUSIC_BANK), bank);
        });
    }

    private string _Install(Action<string> write)
    {
        Directory.CreateDirectory(Root);
        _Check(Root);
        var stage = Path.Combine(Root, STAGING + Path.GetRandomFileName());
        Directory.CreateDirectory(stage);
        try
        {
            write(stage);
            var pack = _Read(new DirectoryInfo(stage), false);
            var installed = _Scan(false);
            var id = _InstallId(pack, installed);
            if (File.Exists(OrderFile)) _Save(installed.Select(item => item.Entry).ToList());

            Directory.Move(stage, Path.Combine(Root, id));
            return id;
        }
        catch
        {
            if (Directory.Exists(stage)) Directory.Delete(stage, true);
            throw;
        }
    }

    private string _InstallId(Pack pack, List<Pack> installed)
    {
        const int second = 2;
        const string numbered = " ({0})";
        var id = _FolderName(pack.Entry.Name);
        if (installed.Any(other => PATHS.Equals(other.Entry.Name, pack.Entry.Name) &&
            other.Files.Count == pack.Files.Count && pack.Files.All(file =>
                other.Files.TryGetValue(file.Key, out var path) && _SameFile(file.Value, path))))
            throw new InvalidDataException(ALREADY);

        var used = Directory.EnumerateFileSystemEntries(Root).Select(Path.GetFileName).ToHashSet(PATHS);
        if (!used.Contains(id)) return id;

        return Enumerable.Range(second, used.Count).Select(index =>
        {
            var suffix = string.Format(numbered, index);
            return id[..Math.Min(id.Length, MAX_ID - suffix.Length)] + suffix;
        }).First(candidate => !used.Contains(candidate));
    }

    private static bool _SameFile(string first, string second)
    {
        using var incoming = File.OpenRead(first);
        using var existing = File.OpenRead(second);
        return incoming.Length == existing.Length && SHA256.HashData(incoming).AsSpan().SequenceEqual(SHA256.HashData(existing));
    }

    private static string _FolderName(string name)
    {
        var id = new string(name.Where(c => !INVALID_CHARS.Contains(c)).Take(MAX_ID).ToArray()).Trim(SPACE, DOT);
        if (!_Safe(id)) throw new InvalidDataException(UNSAFE);

        return id;
    }

    private bool _LyricStream(string name) => gameId == LYRIC && name.EndsWith(STREAM_SUFFIX, IGNORE_CASE);

    private static void _InstallStream(string stage, Stream source, long size, string file, string name)
    {
        if (size <= NONE || size > MAX_EXPANDED) throw new InvalidDataException(UNSUPPORTED);

        if (!PATHS.Equals(file, FIRST_LOAD))
        {
            _InstallModel(stage, source, size, file[..^STREAM_SUFFIX.Length]);
            return;
        }

        _WriteManifest(stage, name);
        _Write(source, Path.Combine(stage, CONTENT, CRYTEK, FIRST_LOAD), size);
    }

    private static void _WriteManifest(string stage, string name)
    {
        using (var manifest = File.Create(Path.Combine(stage, MANIFEST)))
        using (var writer = new Utf8JsonWriter(manifest))
        {
            writer.WriteStartObject();
            writer.WriteString(GAME, LYRIC);
            writer.WriteString(NAME, name);
            writer.WriteEndObject();
        }
    }

    private static void _Write(Stream source, string path, long size)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        var buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(BUFFER);
        try
        {
            var blocks = (int)((size + BUFFER - SINGLE) / BUFFER);
            Enumerable.Range(FIRST, blocks).ToList().ForEach(_ =>
            {
                var chunk = buffer.AsSpan(FIRST, (int)Math.Min(BUFFER, size - output.Position));
                source.ReadExactly(chunk);
                output.Write(chunk);
            });
            if (source.ReadByte() != END) throw new InvalidDataException(BAD_ZIP);
        }
        finally { System.Buffers.ArrayPool<byte>.Shared.Return(buffer); }
    }

    private void _Unpack(string file, string stage)
    {
        using var zip = ZipFile.OpenRead(file);
        if (zip.Entries.Count > MAX_FILES + SINGLE) throw new InvalidDataException(LIMIT);

        var files = zip.Entries.Where(e => e.Name.Length > NONE).ToArray();
        if (files.Length == NONE) throw new InvalidDataException(EMPTY);

        var total = (long)NONE;
        Array.ForEach(files, entry =>
        {
            var parts = entry.FullName.Split(SLASH);
            if (parts.Length > MAX_PARTS || !parts.All(_Safe)) throw new InvalidDataException(UNSAFE);

            if (entry.Length < NONE || entry.Length > MAX_EXPANDED - total) throw new InvalidDataException(LIMIT);

            total += entry.Length;
        });

        if (files.Length == SINGLE && _LyricStream(files[FIRST].Name))
        {
            using var stream = files[FIRST].Open();
            _InstallStream(stage, stream, files[FIRST].Length, files[FIRST].Name, FALLBACK + SEPARATOR + Path.GetFileNameWithoutExtension(file));
            return;
        }

        if (gameId == LYRIC && !files.Any(entry => entry.Name == MANIFEST))
        {
            _UnpackDub(files, stage, Path.GetFileNameWithoutExtension(file));
            return;
        }

        _UnpackFolder(files, stage);
    }

    private void _UnpackFolder(ZipArchiveEntry[] files, string stage)
    {
        var manifests = files.Where(e => e.Name == MANIFEST).ToArray();
        if (manifests.Length != SINGLE) throw new InvalidDataException(BAD_ZIP);

        var manifest = manifests[FIRST];
        if (manifest.Length > MAX_MANIFEST) throw new InvalidDataException(INVALID);

        var prefix = manifest.FullName[..^MANIFEST.Length];
        var names = new HashSet<string>(PATHS);
        Array.ForEach(files, entry =>
        {
            if (!entry.FullName.StartsWith(prefix, StringComparison.Ordinal)) throw new InvalidDataException(BAD_ZIP);

            var name = entry.FullName[prefix.Length..];
            if (name != MANIFEST && !name.StartsWith(Volume + SLASH, StringComparison.Ordinal))
                throw new InvalidDataException(BAD_ZIP);

            if (!names.Add(name)) throw new InvalidDataException(UNSAFE);

            using var stream = entry.Open();
            _Write(stream, Path.Combine(stage, name), entry.Length);
        });
    }
}
