using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Boom.Launcher;

internal sealed class PreloadFiles
{
    private const string WII_RUNTIME = "Boom.Wiiu.Runtime.dll", CTR_RUNTIME = "Boom.Ctr.Runtime.dll";
    private const string STARTUP_TYPE = "MenuStartup", PARK_METHOD = "ParkAtMenu", SCRATCH_PREFIX = ".";
    private const string PRELOAD_OPTION = "--preload";

    private readonly string _run, _scratch;
    private readonly Dictionary<string, byte[]> _original = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (long Size, DateTime Modified)> _inputs = new();

    private static bool _SupportsPreload(string exe, Game game)
    {
        var dll = game.WiiU ? WII_RUNTIME : CTR_RUNTIME;
        using var stream = File.OpenRead(Path.Combine(Path.GetDirectoryName(exe)!, dll));
        using var pe = new PEReader(stream);
        var reader = pe.GetMetadataReader();
        return reader.TypeDefinitions.Select(reader.GetTypeDefinition)
            .Where(type => reader.StringComparer.Equals(type.Name, STARTUP_TYPE))
            .Select(type => type.GetMethods().Any(m =>
                reader.StringComparer.Equals(reader.GetMethodDefinition(m).Name, PARK_METHOD)))
            .FirstOrDefault();
    }

    internal PreloadFiles(ProcessStartInfo info, Game game, GameFiles files, string name)
    {
        if (!_SupportsPreload(info.FileName, game)) throw new InvalidOperationException("Rebuild the game runtime.");

        _run = info.WorkingDirectory;
        _scratch = Path.Combine(_run, SCRATCH_PREFIX + name);
        Array.ForEach(new[] { files.Image, files.DiscKey, files.CommonKey, info.FileName }, input =>
        {
            if (input != null) _inputs[input] = _Stamp(input);
        });
        try
        {
            Directory.CreateDirectory(_scratch);
            Array.ForEach(_Saves(_run).ToArray(), path =>
            {
                const int maxSaveBytes = 4 * 1024 * 1024;
                const int maxSaveFiles = 64;
                var src = Path.Combine(_run, path);
                if (new FileInfo(src).Length > maxSaveBytes || _original.Count >= maxSaveFiles)
                    throw new IOException("Unexpected save layout.");

                var dst = Path.Combine(_scratch, path);
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                File.WriteAllBytes(dst, _original[path] = File.ReadAllBytes(src));
            });
            info.WorkingDirectory = _scratch;
            info.ArgumentList.Add(PRELOAD_OPTION);
        }
        catch { CleanUp(false); throw; }
    }

    private static (long, DateTime) _Stamp(string path)
    {
        var info = new FileInfo(path);
        return (info.Length, info.LastWriteTimeUtc);
    }

    private static IEnumerable<string> _Saves(string root)
    {
        const string marker = "save.formatted";
        var files = SAVE_FOLDERS.SelectMany(folder => _FolderFiles(root, folder));
        return File.Exists(Path.Combine(root, marker)) ? files.Prepend(marker) : files;
    }

    private static readonly string[] SAVE_FOLDERS = ["save", "cec"];
    private static readonly string[] OUTPUTS = ["play.log", "launcher-title.bmp"];

    private static IEnumerable<string> _FolderFiles(string root, string folder)
    {
        var dir = Path.Combine(root, folder);
        if (!Directory.Exists(dir)) return [];

        if (File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint) || Directory.EnumerateDirectories(dir).Any())
            throw new IOException("Unexpected save directory.");

        return Directory.EnumerateFiles(dir).Select(file => Path.Combine(folder, Path.GetFileName(file)));
    }

    internal bool Publish()
    {
        if (_inputs.Any(p => _Stamp(p.Key) != p.Value) ||
            !_original.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(_Saves(_run))) return false;

        if (!_original.All(pair => _Matches(_run, pair) && _Matches(_scratch, pair))) return false;

        var created = _Saves(_scratch).Where(p => !_original.ContainsKey(p)).ToArray();
        Array.ForEach(created, path =>
        {
            var dest = Path.Combine(_run, path);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Move(Path.Combine(_scratch, path), dest);
        });
        return true;
    }

    private static bool _Matches(string root, KeyValuePair<string, byte[]> file) =>
        File.ReadAllBytes(Path.Combine(root, file.Key)).AsSpan().SequenceEqual(file.Value);

    internal void CleanUp(bool played)
    {
        try
        {
            if (!Directory.Exists(_scratch)) return;

            Array.ForEach(OUTPUTS, file =>
            {
                var src = Path.Combine(_scratch, file);
                if (played && File.Exists(src)) File.Move(src, Path.Combine(_run, file), true);
                else File.Delete(src);
            });
            Array.ForEach(_Saves(_scratch).ToArray(), file => File.Delete(Path.Combine(_scratch, file)));
            Array.ForEach(SAVE_FOLDERS, dir =>
            {
                if (Directory.Exists(Path.Combine(_scratch, dir))) Directory.Delete(Path.Combine(_scratch, dir));
            });
            Directory.Delete(_scratch);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
