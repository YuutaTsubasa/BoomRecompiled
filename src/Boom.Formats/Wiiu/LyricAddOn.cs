using System.Buffers.Binary;
using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Boom.Formats.Wiiu;

public enum AddOnStatus { NotFound, WrongGame, InvalidContent, MissingTicket, InvalidTicket, NoEntries, Loaded }

public sealed class LyricAddOn : WiiUContent
{
    public const string OPTION = "--luminous-suits";
    public const string FOLDER_SETTING = "BOOM_LYRIC_DLC", TICKET_SETTING = "BOOM_LYRIC_DLC_TICKET";
    public const ulong TITLE = 0x0005000C10175B00;
    public const string MOUNT = "/vol/aoc0005000c10175b00";
    public const string VOLUME = "/aoc0005000c10175b00";
    private const string DLC = "dlc", WUA = ".wua", PREFIX = "/0005000c10175b00_v";
    private const string APP = "/code/app.xml", META = "/meta/meta.xml", TICKET = "/code/title.tik";
    private const string COS = "/code/cos.xml";
    private const ulong GAME_ID = 0x0005000010175B00, UPDATE_ID = 0x0005000E10175B00;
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

    private LyricAddOn(FolderFiles? folder, WuaArchive? archive, string? ticketPath, out AddOnStatus status)
    {
        _folder = folder;
        _archive = archive;
        var layer = new Dictionary<string, FstFile>(StringComparer.OrdinalIgnoreCase);
        ushort? archiveVersion = null;
        var files = folder?.List(string.Empty, VOLUMES) ?? _InArchive(archive!, out archiveVersion);
        if (files.Any(file => !layer.TryAdd(file.Path, file))) throw new InvalidDataException(INVALID);

        if (archive != null && layer.Count == START)
        {
            Files = [];
            status = AddOnStatus.NotFound;
            return;
        }

        var app = _Xml(layer, APP);
        var meta = _Xml(layer, META);
        if (!_Matches(app) || !_Matches(meta))
        {
            Files = [];
            status = AddOnStatus.WrongGame;
            return;
        }

        _Metadata(app, meta);
        if (archiveVersion.HasValue && archiveVersion != Version) throw new InvalidDataException(INVALID);

        if (layer.ContainsKey(COS)) _Xml(layer, COS);
        Files = layer.Values.Where(file => file.Path.StartsWith(CONTENT, IGNORE))
            .Select(file => file with { Path = VOLUME + file.Path[(CONTENT.Length - 1)..] }).ToArray();
        if (!Files.Any(file => file.Size > START)) throw new InvalidDataException(INVALID);

        var included = layer.ContainsKey(TICKET);
        if (!included && string.IsNullOrEmpty(ticketPath))
        {
            status = AddOnStatus.MissingTicket;
            return;
        }

        status = AddOnStatus.InvalidTicket;
        var ticket = included ? _Read(layer, TICKET) : _ReadTicket(ticketPath!);
        try { _ReadEntries(ticket); }
        finally { Array.Clear(ticket); }

        status = _entries.Count == START ? AddOnStatus.NoEntries : AddOnStatus.Loaded;
    }

    public static bool Available(string path)
    {
        using var addOn = OpenLocal(path);
        return addOn != null;
    }

    private static byte[] _ReadTicket(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length is <= START or > LIMIT) throw new InvalidDataException(INVALID);

        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    public static AddOnStatus Inspect(string source, string? ticketPath = null)
    {
        using var addOn = _Open(source, true, null, out var status, ticketPath);
        return status;
    }

    public static LyricAddOn? OpenLocal(string path) => OpenLocal(path, out _);

    public static LyricAddOn? OpenLocal(string path, out AddOnStatus status) => _Open(path, false, null, out status);

    public static LyricAddOn? OpenForGame(string path, WiiUContent game, out AddOnStatus status,
        string? folder = null, string? ticketPath = null) =>
        string.IsNullOrEmpty(folder) ? _Open(path, false, game, out status) : _Open(folder, true, game, out status, ticketPath);

    private static LyricAddOn? _Open(string path, bool direct, WiiUContent? game, out AddOnStatus status, string? ticketPath = null)
    {
        status = AddOnStatus.NotFound;
        FolderFiles? folder = null;
        WuaArchive? archive = null;
        try
        {
            var source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            var dlc = direct ? source : _LocalFolder(source);
            if (Directory.Exists(dlc)) folder = new FolderFiles(dlc);
            else if (source.EndsWith(WUA, IGNORE) && File.Exists(source))
            {
                status = AddOnStatus.InvalidContent;
                archive = new WuaArchive(source);
            }
            else return null;

            status = AddOnStatus.InvalidContent;
            var addOn = new LyricAddOn(folder, archive, ticketPath, out status);
            if (game != null && status != AddOnStatus.NotFound && !_MatchesGame(game)) status = AddOnStatus.WrongGame;
            if (status == AddOnStatus.Loaded) return addOn;

            addOn.Dispose();
            return null;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException
            or XmlException or OverflowException or ArgumentException)
        {
            if (status == AddOnStatus.Loaded) status = AddOnStatus.WrongGame;
            folder?.Dispose();
            archive?.Dispose();
            return null;
        }
    }

    private static string? _LocalFolder(string source)
    {
        var root = Directory.Exists(source) ? source : Path.GetDirectoryName(source);
        return root == null ? null : Path.Combine(root, DLC);
    }

    private static IEnumerable<FstFile> _InArchive(WuaArchive archive, out ushort? version)
    {
        var latest = archive.Files.Where(file => file.Path.StartsWith(PREFIX, IGNORE)).Select(file =>
        {
            int split = file.Path.IndexOf(SLASH, PREFIX.Length);
            if (split < PREFIX.Length || !ushort.TryParse(file.Path.AsSpan(PREFIX.Length, split - PREFIX.Length),
                NumberStyles.None, CultureInfo.InvariantCulture, out var number)) throw new InvalidDataException(INVALID);

            return (Version: number, Root: file.Path[..split], File: file with { Path = file.Path[split..] });
        }).GroupBy(item => item.Version).MaxBy(group => group.Key);
        version = latest?.Key;
        if (latest == null) return [];

        var root = latest.First().Root;
        if (latest.Any(item => !item.Root.Equals(root, StringComparison.Ordinal))) throw new InvalidDataException(INVALID);

        return latest.Select(item => item.File);
    }

    private byte[] _Read(Dictionary<string, FstFile> layer, string path)
    {
        if (!layer.TryGetValue(path, out var file) || file.Size is <= START or > LIMIT) throw new InvalidDataException(INVALID);

        var buffer = new byte[(int)file.Size];
        if (ReadAt(file, START, buffer) != buffer.Length) throw new InvalidDataException(INVALID);

        return buffer;
    }

    private XElement _Xml(Dictionary<string, FstFile> layer, string name) => _Parse(_Read(layer, name));

    private static bool _MatchesGame(WiiUContent game)
    {
        var file = game.Files.FirstOrDefault(item => item.Path.Equals(META, IGNORE));
        if (file.Size is <= START or > LIMIT) return false;

        var bytes = new byte[(int)file.Size];
        return game.ReadAt(file, START, bytes) == bytes.Length &&
            ulong.TryParse(_Parse(bytes).Element(TITLE_ID)?.Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var id) &&
            id is GAME_ID or UPDATE_ID;
    }

    private static XElement _Parse(byte[] data)
    {
        using var input = new MemoryStream(data);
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
        if (!ushort.TryParse(app.Element(TITLE_VERSION)?.Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var version) ||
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
