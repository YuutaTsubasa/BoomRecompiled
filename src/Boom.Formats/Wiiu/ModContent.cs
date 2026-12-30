namespace Boom.Formats.Wiiu;

public sealed class ModContent : WiiUContent
{
    public const string LUMINOUS_STYLE = "--luminous-style";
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

    public static WiiUContent Mount(WiiUContent source, ModLibrary? library, Action<string> replaced,
        Action<string>? skipped = null, bool luminousStyle = false)
    {
        var files = library?.Resolve() ?? new Dictionary<string, string>();
        return files.Count == NONE && !luminousStyle ? source :
            new ModContent(source, library?.Root ?? string.Empty, files, replaced, skipped, luminousStyle);
    }

    private ModContent(WiiUContent source, string root, IReadOnlyDictionary<string, string> files,
        Action<string> replaced, Action<string>? skipped, bool luminousStyle)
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
        StreamOverrides resources;
        try
        {
            materials = MaterialOverride.Collect(files);
            resources = new StreamOverrides(files);
        }
        catch (InvalidDataException ex)
        {
            skipped?.Invoke(ex.Message);
            return;
        }

        var defaults = luminousStyle ? MaterialOverride.WithLuminousStyle(materials) : materials;

        Files.Where(file => file.Path.StartsWith(CONTENT, StringComparison.OrdinalIgnoreCase) &&
            file.Path.EndsWith(STREAM, StringComparison.OrdinalIgnoreCase)).ToList().ForEach(file =>
        {
            var active = _paths.Contains(file.Path) ? materials : defaults;
            var models = resources.AppliesTo(file.Path) ? resources : null;
            if (active.Count == NONE && models == null) return;

            _streams.Add(file.Path, new Lazy<MaterialStream>(() => _Overlay(file, models, active, replaced, skipped)));
        });
    }

    private MaterialStream _Overlay(FstFile file, StreamOverrides? models,
        IReadOnlyDictionary<string, MaterialOverride> active, Action<string> replaced, Action<string>? skipped)
    {
        var overlay = new MaterialStream(file, _Read, models);
        var matched = new List<string>();
        try { overlay.Scan(active, matched.Add); }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or OverflowException
            or System.Xml.XmlException or ArgumentException)
        {
            skipped?.Invoke(file.Path);
            return new MaterialStream(file, _Read);
        }

        matched.ForEach(name => replaced(file.Path + SEPARATOR + name));
        return overlay;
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
