using System.Buffers.Binary;
using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Boom.Formats.Wiiu;

public sealed class LyricAddOn : WiiUContent
{
    public const string OPTION = "--luminous-suits";
    public const ulong TITLE = 0x0005000C10175B00;
    public const string MOUNT = "/vol/aoc0005000c10175b00";
    public const string VOLUME = "/aoc0005000c10175b00";
    private const string DLC = "dlc", WUA = ".wua", PREFIX = "/0005000c10175b00_v";
    private const string APP = "/code/app.xml", META = "/meta/meta.xml", TICKET = "/code/title.tik";
    private const string CONTENT = "/content/", TITLE_ID = "title_id", TITLE_VERSION = "title_version", GROUP = "group_id";
    private const int START = 0, LIMIT = 1024 * 1024;
    private const char SLASH = '/';
    private const StringComparison IGNORE = StringComparison.OrdinalIgnoreCase;
    private const string INVALID = "Missing or incomplete Rise of Lyric add-on.";
    private static readonly string[] VOLUMES = ["code", "content", "meta"];
    private readonly FolderFiles? _folder;
    private readonly WuaArchive? _archive;
    private readonly HashSet<ushort> _entries = [];
    private int _version;
    public override int Version => _version;
    public uint Group { get; private set; }
    public override IReadOnlyList<FstFile> Files { get; }
    public bool Includes(ushort entry) => _entries.Contains(entry);

    private LyricAddOn(FolderFiles? folder, WuaArchive? archive)
    {
        _folder = folder;
        _archive = archive;
        var layer = new Dictionary<string, FstFile>(StringComparer.OrdinalIgnoreCase);
        var files = folder?.List(string.Empty, VOLUMES) ?? _InArchive(archive!);
        if (files.Any(file => !layer.TryAdd(file.Path, file))) throw new InvalidDataException(INVALID);

        _Metadata(_Xml(layer, APP), _Xml(layer, META));
        var ticket = _Read(layer, TICKET);
        try { _ReadEntries(ticket); }
        finally { Array.Clear(ticket); }

        Files = layer.Values.Where(file => file.Path.StartsWith(CONTENT, IGNORE))
            .Select(file => file with { Path = VOLUME + file.Path[(CONTENT.Length - 1)..] }).ToArray();
        if (_entries.Count == START || !Files.Any(file => file.Size > START)) throw new InvalidDataException(INVALID);
    }

    public static bool Available(string path)
    {
        using var addOn = OpenLocal(path);
        return addOn != null;
    }

    public static LyricAddOn? OpenLocal(string path)
    {
        FolderFiles? folder = null;
        WuaArchive? archive = null;
        try
        {
            var source = Path.GetFullPath(path);
            var root = Directory.Exists(source) ? source : Path.GetDirectoryName(source);
            if (root == null) return null;

            var dlc = Path.Combine(root, DLC);
            if (Directory.Exists(dlc)) folder = new FolderFiles(dlc);
            else if (source.EndsWith(WUA, IGNORE)) archive = new WuaArchive(source);
            else return null;

            return new LyricAddOn(folder, archive);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException
            or XmlException or OverflowException or ArgumentException)
        {
            folder?.Dispose();
            archive?.Dispose();
            return null;
        }
    }

    private static IEnumerable<FstFile> _InArchive(WuaArchive archive)
    {
        return archive.Files.Where(file => file.Path.StartsWith(PREFIX, IGNORE)).Select(file =>
        {
            int split = file.Path.IndexOf(SLASH, PREFIX.Length);
            if (split < PREFIX.Length || !ushort.TryParse(file.Path.AsSpan(PREFIX.Length, split - PREFIX.Length),
                NumberStyles.None, CultureInfo.InvariantCulture, out _)) throw new InvalidDataException(INVALID);

            return file with { Path = file.Path[split..] };
        });
    }

    private byte[] _Read(Dictionary<string, FstFile> layer, string path)
    {
        if (!layer.TryGetValue(path, out var file) || file.Size is <= START or > LIMIT) throw new InvalidDataException(INVALID);

        var buffer = new byte[(int)file.Size];
        if (ReadAt(file, START, buffer) != buffer.Length) throw new InvalidDataException(INVALID);

        return buffer;
    }

    private XElement _Xml(Dictionary<string, FstFile> layer, string name)
    {
        using var input = new MemoryStream(_Read(layer, name));
        using var reader = XmlReader.Create(input, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = LIMIT
        });
        return XElement.Load(reader);
    }

    private static bool _Matches(XElement data) => ulong.TryParse(data.Element(TITLE_ID)?.Value,
        NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var id) && id == TITLE;

    private void _Metadata(XElement app, XElement meta)
    {
        if (!_Matches(app) || !_Matches(meta) ||
            !ushort.TryParse(app.Element(TITLE_VERSION)?.Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var version) ||
            !ushort.TryParse(meta.Element(TITLE_VERSION)?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var declared) ||
            declared != version || !uint.TryParse(app.Element(GROUP)?.Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var group))
            throw new InvalidDataException(INVALID);

        _version = version;
        Group = group;
    }

    private void _ReadEntries(byte[] data)
    {
        const int title = 0x1DC, extension = 0x2A4, table = 8, count = 12, stride = 14, minimum = 20;
        const int kind = 16, permissions = 3, maxSections = 64;
        if (BinaryPrimitives.ReadUInt64BigEndian(data.AsSpan(title)) != TITLE) throw new InvalidDataException(INVALID);

        int start = checked(extension + BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(extension + table)));
        int total = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(extension + count));
        int step = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(extension + stride));
        if (start < extension + kind || step < minimum || total > maxSections || start > data.Length - total * step)
            throw new InvalidDataException(INVALID);

        Array.ForEach(Enumerable.Range(START, total).ToArray(), index =>
        {
            int offset = start + index * step;
            if (BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(offset + kind)) == permissions)
                _ReadRights(data, extension, offset);
        });
    }

    private void _ReadRights(byte[] data, int extension, int offset)
    {
        const int word = sizeof(uint), count = 4, size = 8, entrySize = 132, bits = 8, perEntry = 1024, maxEntries = 64;
        int start = checked(extension + BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(offset)));
        int entries = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(offset + count));
        if (entries is <= START or > maxEntries || start < extension || start > data.Length - entries * entrySize ||
            BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(offset + size)) != entrySize) throw new InvalidDataException(INVALID);

        Array.ForEach(Enumerable.Range(START, entries).ToArray(), index =>
        {
            int record = start + index * entrySize;
            uint first = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(record));
            if (first > ushort.MaxValue) throw new InvalidDataException(INVALID);

            Array.ForEach(Enumerable.Range(START, perEntry).ToArray(), bit =>
            {
                var value = data[record + word + bit / bits];
                if (BitHelper.HasFlag(value, (uint)BitHelper.BlockSize(bit % bits))) _entries.Add(checked((ushort)(first + bit)));
            });
        });
    }

    public override int ReadAt(FstFile file, long position, Span<byte> destination) =>
        _archive != null ? _archive.ReadAt(file, position, destination) : _folder!.ReadAt(file, position, destination);

    public override void Dispose()
    {
        _archive?.Dispose();
        _folder?.Dispose();
    }
}
