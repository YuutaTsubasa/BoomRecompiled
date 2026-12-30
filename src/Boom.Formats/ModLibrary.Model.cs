using System.Buffers.Binary;
using System.Text;
using Boom.Formats.Wiiu;

namespace Boom.Formats;

public sealed partial class ModLibrary
{
    private const string STREAM_SUFFIX = ".wiiu.stream";
    private const string BAD_MODEL = "Expected a SynergyTools model pack with supported assets.";
    private const char BACKSLASH = '\\';
    private const int METADATA = sizeof(uint) + sizeof(ushort) + sizeof(short), SKIN = sizeof(short);
    private const int MODEL_DEPTH = MAX_DEPTH - 2;
    private static readonly UTF8Encoding STRICT_UTF8 = new(false, true);

    private static void _InstallModel(string stage, Stream input, long size, string name)
    {
        if (size > StreamOverrides.MAX_PACK || string.IsNullOrWhiteSpace(name))
            throw new InvalidDataException(BAD_MODEL);

        try
        {
            var bytes = new byte[(int)size];
            input.ReadExactly(bytes);
            var cursor = new CryCursor(bytes);
            if (input.ReadByte() != END || !cursor.Take(StreamOverrides.MAGIC.Length).Span.SequenceEqual(StreamOverrides.MAGIC))
                throw new InvalidDataException(BAD_MODEL);

            _WriteManifest(stage, name);
            _UnpackEntries(stage, cursor);
        }
        catch (Exception ex) when (ex is OverflowException or DecoderFallbackException or EndOfStreamException)
        {
            throw new InvalidDataException(BAD_MODEL, ex);
        }
    }

    private static void _UnpackEntries(string stage, CryCursor cursor)
    {
        var names = new HashSet<string>(PATHS);
        long total = NONE;
        bool Extract(int index)
        {
            if (cursor.End) return true;

            var stored = cursor.BigEndian();
            var raw = cursor.BigEndian();
            if (stored is < NONE or > StreamOverrides.MAX_ASSET || raw is <= NONE or > StreamOverrides.MAX_ASSET ||
                (total += raw) > StreamOverrides.MAX_PACK) throw new InvalidDataException(BAD_MODEL);

            var metadata = cursor.Take(METADATA);
            var variant = BinaryPrimitives.ReadInt16BigEndian(metadata.Span[^SKIN..]);
            var path = _ModelPath(cursor);
            var target = StreamOverrides.Key(path, variant);
            if (!names.Add(target)) throw new InvalidDataException(UNSAFE);

            _WriteAsset(Path.Combine(stage, target), path, raw, variant, stored, cursor);
            return false;
        }

        if ((!Enumerable.Range(FIRST, MAX_FILES).Any(Extract) && !cursor.End) || names.Count == NONE)
            throw new InvalidDataException(BAD_MODEL);
    }

    private static void _WriteAsset(string output, string path, int raw, short variant, int stored, CryCursor cursor)
    {
        var payload = cursor.Take(stored == NONE ? raw : stored);
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        using var file = new FileStream(output, FileMode.CreateNew, FileAccess.Write);
        if (stored == NONE) file.Write(payload.Span);
        else file.Write(new CryEntry(path, raw, payload, true, variant).Decode());
    }

    private static string _ModelPath(CryCursor cursor)
    {
        var bytes = cursor.Terminated(StreamOverrides.MAX_NAME);
        var path = STRICT_UTF8.GetString(bytes.Span).Replace(BACKSLASH, SLASH);
        var parts = path.Split(SLASH);
        if (parts.Length > MODEL_DEPTH || !parts.All(_Safe)) throw new InvalidDataException(UNSAFE);

        return path;
    }
}
