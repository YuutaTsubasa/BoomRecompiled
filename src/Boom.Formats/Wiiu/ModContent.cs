namespace Boom.Formats.Wiiu;

public sealed class ModContent : WiiUContent
{
    private const string CONTENT = "/content/";
    private const string FIRST_LOAD = CONTENT + "Sonic_Crytek/first_load.wiiu.stream";
    private const string STREAM = ".wiiu.stream", SEPARATOR = " / ";
    private readonly Dictionary<string, Lazy<MaterialStream>> _streams = new(StringComparer.OrdinalIgnoreCase);
    private const int PREFIX = 1, NONE = 0;
    private readonly WiiUContent _source;
    private readonly FolderFiles _folder;
    private readonly HashSet<string> _paths = new(StringComparer.OrdinalIgnoreCase);
    public override IReadOnlyList<FstFile> Files { get; }
    public override int Version => _source.Version;
    public bool ReplacesFirstLoad => _paths.Contains(FIRST_LOAD);

    public static WiiUContent Mount(WiiUContent source, ModLibrary library, Action<string> replaced,
        Action<string>? skipped = null)
    {
        var files = library.Resolve();
        return files.Count == NONE ? source : new ModContent(source, library.Root, files, replaced, skipped);
    }

    private ModContent(WiiUContent source, string root, IReadOnlyDictionary<string, string> files,
        Action<string> replaced, Action<string>? skipped)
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

        Dictionary<string, MaterialOverride> materials;
        try { materials = MaterialOverride.Collect(files); }
        catch (InvalidDataException ex)
        {
            skipped?.Invoke(ex.Message);
            return;
        }

        if (materials.Count == NONE) return;

        Files.Where(file => file.Path.StartsWith(CONTENT, StringComparison.OrdinalIgnoreCase) &&
            file.Path.EndsWith(STREAM, StringComparison.OrdinalIgnoreCase)).ToList().ForEach(file =>
        {
            _streams.Add(file.Path, new Lazy<MaterialStream>(() =>
            {
                var overlay = new MaterialStream(file, _Read);
                var matched = new List<string>();
                try { overlay.Scan(materials, matched.Add); }
                catch (Exception ex) when (ex is InvalidDataException or EndOfStreamException or OverflowException
                    or System.Xml.XmlException or ArgumentException)
                {
                    skipped?.Invoke(file.Path);
                    return new MaterialStream(file, _Read);
                }

                matched.ForEach(name => replaced(file.Path + SEPARATOR + name));
                return overlay;
            }));
        });
    }

    public override FstFile Resolve(FstFile file) => _streams.TryGetValue(file.Path, out var stream) ? stream.Value.File : file;

    public override int ReadAt(FstFile file, long position, Span<byte> destination) =>
        _streams.TryGetValue(file.Path, out var stream) ? stream.Value.ReadAt(position, destination) : _Read(file, position, destination);

    private int _Read(FstFile file, long position, Span<byte> destination) =>
        _paths.Contains(file.Path) ? _folder.ReadAt(file, position, destination) : _source.ReadAt(file, position, destination);

    public override void Dispose()
    {
        _folder.Dispose();
        _source.Dispose();
    }
}
