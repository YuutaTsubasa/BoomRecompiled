using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Boom.Formats.Wiiu;

internal sealed class StreamOverrides
{
    internal readonly record struct Payload(byte[] Bytes, uint Checksum);
    internal readonly record struct Asset(string Pack, string Name, short Variant, Lazy<Payload> Data)
    {
        internal bool Model => Name.EndsWith(CHARACTER, IGNORE_CASE) || Name.EndsWith(GEOMETRY, IGNORE_CASE);
        internal bool Texture => Name.EndsWith(TEXTURE, IGNORE_CASE);

        internal byte[] NewHeader(ushort tag)
        {
            var bytes = new byte[HEADER + Encoding.UTF8.GetByteCount(Name) + NEXT];
            Encoding.UTF8.GetBytes(Name, bytes.AsSpan(HEADER));
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(TAG), tag);
            BinaryPrimitives.WriteInt16BigEndian(bytes.AsSpan(SKIN), Variant);
            return UpdateHeader(bytes);
        }

        internal byte[] UpdateHeader(byte[] header)
        {
            BinaryPrimitives.WriteInt32BigEndian(header, FIRST);
            BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(SIZE), Data.Value.Bytes.Length);
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(HASH), Data.Value.Checksum);
            return header;
        }
    }

    internal const int HEADER = 16, MAX_NAME = 1024, MAX_ASSET = 64 * 1024 * 1024, MAX_PACK = 4 * MAX_ASSET;
    internal static readonly byte[] MAGIC = "strm"u8.ToArray();
    private const string PREFIX = "content/StreamOverrides/", LEVELS = "/content/Sonic_Crytek/Levels/";
    private const string INVALID = "Invalid model resource. Check the path, skin number and file size.";
    private const int FIRST = 0, NEXT = 1, LAST_SKIN = 4, SIZE = 4, HASH = 8, SKIN = 14;
    internal const int TAG = 12;
    private const string CHARACTER = ".chr", GEOMETRY = ".cgf", ANIMATIONS = ".dba", MATERIAL = ".mtl", TEXTURE = ".dds";
    private const char BACKSLASH = '\\', SLASH = '/';
    private const StringComparison IGNORE_CASE = StringComparison.OrdinalIgnoreCase;
    private readonly Dictionary<string, Asset> _assets = new(StringComparer.OrdinalIgnoreCase);

    internal static string Key(string name, short variant)
    {
        if (variant is < -LAST_SKIN or > LAST_SKIN || Encoding.UTF8.GetByteCount(name) >= MAX_NAME ||
            Path.GetExtension(name).ToLowerInvariant() is not (CHARACTER or GEOMETRY or ANIMATIONS or MATERIAL or TEXTURE))
            throw new InvalidDataException(INVALID);

        return PREFIX + variant.ToString(CultureInfo.InvariantCulture) + SLASH + name;
    }

    internal static void Validate(IReadOnlyDictionary<string, string> files) => _ = new StreamOverrides(files);

    internal StreamOverrides(IReadOnlyDictionary<string, string> files)
    {
        long total = FIRST;
        files.Where(pair => pair.Key.StartsWith(PREFIX, IGNORE_CASE)).ToList().ForEach(pair =>
        {
            var (key, file) = pair;
            var separator = key.IndexOf(SLASH, PREFIX.Length);
            if (separator < FIRST || !short.TryParse(key.AsSpan(PREFIX.Length, separator - PREFIX.Length),
                NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var variant)) throw new InvalidDataException(INVALID);

            var name = key[(separator + NEXT)..];
            var length = new FileInfo(file).Length;
            if (length is <= FIRST or > MAX_ASSET || (total += length) > MAX_PACK ||
                !key.Equals(Key(name, variant), IGNORE_CASE)) throw new InvalidDataException(INVALID);

            var pack = file[..^key.Length];
            var entry = new Lazy<Payload>(() => _Load(file, (int)length));
            _assets.Add(key, new Asset(pack, name, variant, entry));
        });
    }

    internal bool AppliesTo(string path) => _assets.Count > FIRST && path.StartsWith(LEVELS, IGNORE_CASE);

    internal Asset? Find(string name, short variant) => _assets.TryGetValue(
        PREFIX + variant.ToString(CultureInfo.InvariantCulture) + SLASH + name.Replace(BACKSLASH, SLASH), out var asset) ? asset : null;

    internal IEnumerable<Asset> Extras(HashSet<Asset> matches)
    {
        var packs = matches.Where(asset => asset.Model).Select(asset => asset.Pack).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return _assets.Values.Where(asset => asset.Texture && packs.Contains(asset.Pack) && !matches.Contains(asset));
    }

    private static Payload _Load(string file, int length)
    {
        using var input = File.OpenRead(file);
        if (input.Length != length) throw new InvalidDataException(INVALID);

        var data = new byte[length];
        input.ReadExactly(data);
        return new Payload(data, BitHelper.StreamChecksum(data));
    }
}
