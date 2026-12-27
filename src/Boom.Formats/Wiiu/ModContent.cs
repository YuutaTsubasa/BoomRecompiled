namespace Boom.Formats.Wiiu;

public sealed class ModContent : WiiUContent
{
    private const string CONTENT = "/content/";
    private const int PREFIX = 1, NONE = 0;
    private readonly WiiUContent _source;
    private readonly FolderFiles _folder;
    private readonly HashSet<string> _paths = new(StringComparer.OrdinalIgnoreCase);
    public override IReadOnlyList<FstFile> Files { get; }
    public override int Version => _source.Version;

    public static WiiUContent Mount(WiiUContent source, ModLibrary library, Action<string> replaced)
    {
        var files = library.Resolve();
        return files.Count == NONE ? source : new ModContent(source, library.Root, files, replaced);
    }

    private ModContent(WiiUContent source, string root, IReadOnlyDictionary<string, string> files, Action<string> replaced)
    {
        _source = source;
        _folder = new FolderFiles(root);
        Files = source.Files.Select(original =>
        {
            if (!original.Path.StartsWith(CONTENT, StringComparison.OrdinalIgnoreCase)
                || !files.TryGetValue(original.Path[PREFIX..], out var path)) return original;

            var file = _folder.Add(original.Path, new FileInfo(path));
            _paths.Add(file.Path);
            replaced(file.Path);
            return file;
        }).ToArray();
    }

    public override int ReadAt(FstFile file, long position, Span<byte> destination) =>
        _paths.Contains(file.Path) ? _folder.ReadAt(file, position, destination) : _source.ReadAt(file, position, destination);

    public override void Dispose()
    {
        _folder.Dispose();
        _source.Dispose();
    }
}
