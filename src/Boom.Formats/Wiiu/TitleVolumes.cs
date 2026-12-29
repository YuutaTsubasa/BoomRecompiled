using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Boom.Formats.Wiiu;

internal sealed class TitleVolumes : WiiUContent
{
    private const string BASE_ID = "0005000010175b00", UPDATE_ID = "0005000e10175b00";
    private const string BASE_ROOT = "/" + BASE_ID + "_v0/", UPDATE_ROOT = "/" + UPDATE_ID + "_v16/";
    private const string SLASH = "/", VERSION_PREFIX = "_v";
    private const string ID_FIELD = "title_id", VERSION_FIELD = "title_version", PRODUCT_FIELD = "product_code";
    private const int START = 0;
    private const string PRODUCT = "WUP-P-BSSE", UPDATE_FOLDER = "update";
    private const string APP = "/code/app.xml", META = "/meta/meta.xml";
    private const string CONTENT = "/content/";
    private const string FRONTEND = "/content/Sonic_Crytek/frontend.wiiu.stream";
    private const string WRONG_TITLE = "Choose the US version of Rise of Lyric (BSSE).";
    private const string WRONG_VERSION = "Choose the US base game or its v16 update (1.1.0).";
    private const string INCOMPLETE = "Incomplete game. Check code, content and meta in the game folder.";
    private const int MAX_XML = 1024 * 1024;
    private const StringComparison IGNORE_CASE = StringComparison.OrdinalIgnoreCase;
    private static readonly string[] VOLUMES = ["code", "content", "meta"];
    private readonly WuaArchive? _archive;
    private readonly FolderFiles? _folder;
    private readonly WiiUContent? _base;
    private readonly Dictionary<string, FstFile> _files = new(StringComparer.OrdinalIgnoreCase);
    private int _version;
    public override int Version => _version;
    public override IReadOnlyList<FstFile> Files { get; }

    private TitleVolumes(WuaArchive? archive, FolderFiles? folder, bool automatic)
    {
        _archive = archive;
        _folder = folder;
        _AddLayer(false);
        if (!_files.TryGetValue(FRONTEND, out var frontend) || frontend.Size <= 0 || !_files.ContainsKey(PROGRAM))
            throw new InvalidDataException(INCOMPLETE);

        if (automatic) _AddLayer(true);
        else if (_version != BASE_VERSION)
            throw new InvalidDataException("This merged game has no original layer. Select an unmodified base game.");

        Files = _files.Values.ToArray();
        _ = Executable;
    }

    private TitleVolumes(WiiUContent game, FolderFiles folder)
    {
        _folder = folder;
        _base = game;
        _AddLayer(true);
        if (_version != PATCH_VERSION) throw new InvalidDataException(WRONG_VERSION);

        Files = game.Files.Where(file => !_files.ContainsKey(file.Path)).Concat(_files.Values).ToArray();
        _ = Executable;
    }

    internal static TitleVolumes Apply(WiiUContent game, string path)
    {
        const string missing = "Choose the extracted US v16 update folder containing code, content and meta.";
        if (!Path.IsPathFullyQualified(path) || !Directory.Exists(path)) throw new InvalidDataException(missing);

        var folder = new FolderFiles(Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)));
        try { return new TitleVolumes(game, folder); }
        catch { folder.Dispose(); throw; }
    }

    internal static TitleVolumes FromArchive(string path, bool automatic)
    {
        var source = new WuaArchive(path);
        try { return new TitleVolumes(source, null, automatic); }
        catch { source.Dispose(); throw; }
    }

    internal static TitleVolumes FromFolder(string path, bool automatic)
    {
        var source = new FolderFiles(path);
        try { return new TitleVolumes(null, source, automatic); }
        catch { source.Dispose(); throw; }
    }

    private IEnumerable<FstFile> _Layer(bool update)
    {
        if (_archive == null) return _folder!.List(update && _base == null ? UPDATE_FOLDER : string.Empty, VOLUMES);

        var root = update ? UPDATE_ROOT : BASE_ROOT;
        var prefix = SLASH + (update ? UPDATE_ID : BASE_ID) + VERSION_PREFIX;
        if (_archive.Files.Any(f => f.Path.StartsWith(prefix, IGNORE_CASE) && !f.Path.StartsWith(root, IGNORE_CASE)))
            throw new InvalidDataException(WRONG_VERSION);

        return _archive.Files.Where(f => f.Path.StartsWith(root, IGNORE_CASE))
            .Select(f => f with { Path = f.Path[(root.Length - 1)..] })
            .Where(f => VOLUMES.Any(v => f.Path.StartsWith(SLASH + v + SLASH, IGNORE_CASE)));
    }

    private void _AddLayer(bool update)
    {
        var layer = new Dictionary<string, FstFile>(StringComparer.OrdinalIgnoreCase);
        if (_Layer(update).Any(file => !layer.TryAdd(file.Path, file)))
            throw new InvalidDataException("Duplicate Wii U file name.");

        if (layer.Count == 0)
        {
            if (update && (_folder == null || !_folder.HasDirectory(UPDATE_FOLDER))) return;

            throw new InvalidDataException(_archive == null ? INCOMPLETE : "Choose a WUA containing the US base game.");
        }

        if (!layer.TryGetValue(APP, out var app) || !layer.TryGetValue(META, out var meta))
            throw new InvalidDataException(INCOMPLETE);

        var version = _ValidateMetadata(app, meta);
        if (update && !_CompleteUpdate(layer, version))
            throw new InvalidDataException("Use one complete US v16 update with an unmodified base game.");

        if (!update && _archive != null && version != BASE_VERSION) throw new InvalidDataException(WRONG_VERSION);

        _version = version;
        layer.Values.ToList().ForEach(file => _files[file.Path] = file);
    }

    private bool _CompleteUpdate(Dictionary<string, FstFile> layer, int version) =>
        version == PATCH_VERSION && _version == BASE_VERSION && layer.ContainsKey(PROGRAM) &&
        layer.Values.Any(file => file.Path.StartsWith(CONTENT, IGNORE_CASE) && file.Size > START);

    private int _ValidateMetadata(FstFile app, FstFile meta)
    {
        var details = _ReadXml(meta);
        var info = _ReadXml(app);
        var title = _Field(info, ID_FIELD);
        var metaTitle = _Field(details, ID_FIELD);
        if (!_Field(details, PRODUCT_FIELD).Equals(PRODUCT, IGNORE_CASE) ||
            !_MatchesTitle(title) || !_MatchesTitle(metaTitle))
            throw new InvalidDataException(WRONG_TITLE);

        if (!int.TryParse(_Field(info, VERSION_FIELD), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var version) ||
            !int.TryParse(_Field(details, VERSION_FIELD), NumberStyles.None, CultureInfo.InvariantCulture, out var declared) ||
            version != declared || version is not (BASE_VERSION or PATCH_VERSION))
            throw new InvalidDataException(WRONG_VERSION);

        if (version == BASE_VERSION && (!title.Equals(BASE_ID, IGNORE_CASE) || !metaTitle.Equals(BASE_ID, IGNORE_CASE)))
            throw new InvalidDataException(WRONG_VERSION);

        return version;
    }

    private static bool _MatchesTitle(string value) => value.Equals(BASE_ID, IGNORE_CASE) || value.Equals(UPDATE_ID, IGNORE_CASE);

    private static string _Field(XElement xml, string name) => xml.Element(name)?.Value.Trim() ?? string.Empty;

    private XElement _ReadXml(FstFile file)
    {
        if (file.Size is <= 0 or > MAX_XML) throw new InvalidDataException(INCOMPLETE);

        var bytes = new byte[(int)file.Size];
        if (_ReadLayer(file, START, bytes) != bytes.Length) throw new InvalidDataException(INCOMPLETE);

        using var data = new MemoryStream(bytes);
        try
        {
            using var reader = XmlReader.Create(data, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MAX_XML
            });
            return XElement.Load(reader);
        }
        catch (XmlException ex) { throw new InvalidDataException("Check the Wii U app.xml and meta.xml files.", ex); }
    }

    public override int ReadAt(FstFile file, long position, Span<byte> destination)
    {
        if (_base != null && !_files.ContainsKey(file.Path)) return _base.ReadAt(file, position, destination);

        return _ReadLayer(file, position, destination);
    }

    private int _ReadLayer(FstFile file, long position, Span<byte> destination) =>
        _archive != null ? _archive.ReadAt(file, position, destination) : _folder!.ReadAt(file, position, destination);

    public override void Dispose()
    {
        _base?.Dispose();
        _archive?.Dispose();
        _folder?.Dispose();
    }
}
