using System.Buffers.Binary;
using System.Text;
using System.Xml.Linq;
using Boom.Titles.Collections;

namespace Boom.Titles.Assets;

internal sealed class CryEntry(string name,
    int size,
    ReadOnlyMemory<byte> storage,
    bool compressed,
    short variant)
{
    private const int START = 0;
    public string Name { get; } = name;
    public int Size { get; } = size;
    public ReadOnlyMemory<byte> Storage { get; } = storage;
    public bool Compressed { get; } = compressed;
    public short Variant { get; } = variant;

    private const int OPERATION = 64;
    private const int VARINT_BASE = 128;
    private const int MINIMUM_MATCH = 3;
    private const int PREFLIGHT_RATIO = 1024;
    private const int ONE_BYTE = 1;

    public byte[] Decode()
    {
        if (!Compressed)
            return Storage.ToArray();

        if (Size > (long)Storage.Length * PREFLIGHT_RATIO)
            _Expand(null);
        var result = new byte[Size];
        _Expand(result);
        return result;
    }

    private void _Expand(byte[]? result)
    {
        var cursor = new CryCursor(Storage);
        var position = START;
        Sequence.Repeat(Storage.Length, () =>
        {
            if (cursor.End)
                return false;

            var token = cursor.Byte();
            var match = token % VARINT_BASE >= OPERATION;
            var length = cursor.Integer(token, token % OPERATION);
            if (match)
                length = checked(length + MINIMUM_MATCH);
            if (length > Size - position)
                throw new InvalidDataException($"Expanded data exceeds {Name}");

            if (match)
            {
                _CopyMatch(cursor, position, length, result);
            }
            else
            {
                var literal = cursor.Take(length);
                if (result != null)
                    literal.Span.CopyTo(result.AsSpan(position));
            }

            position += length;
            return true;
        });
        if (position != Size)
            throw new InvalidDataException($"Short payload in {Name}");
    }

    private void _CopyMatch(CryCursor cursor, int position, int length, byte[]? result)
    {
        var distance = cursor.Integer();
        if (distance < ONE_BYTE || distance > position)
            throw new InvalidDataException($"Invalid match distance in {Name}");

        var filled = START;
        var repeat = distance;
        Sequence.Repeat(length, () =>
        {
            if (filled == length || result == null)
                return false;

            var count = Math.Min(repeat, length - filled);
            result.AsSpan(position - distance, count).CopyTo(result.AsSpan(position + filled));
            filled += count;
            repeat = checked(distance + filled);
            return true;
        });
    }
}

internal sealed class CryCursor(ReadOnlyMemory<byte> data)
{
    private const int MIN_OFFSET = 0;
    private const byte TERMINATOR = 0;
    private const int VARINT_BASE = 128;
    private const int BYTE_SIZE = 1;
    private const int WORD_SIZE = sizeof(int);

    public int Position { get; private set; }
    public bool End => Position == data.Length;
    public ReadOnlyMemory<byte> Take(int length)
    {
        if (length < MIN_OFFSET || length > data.Length - Position)
            throw new InvalidDataException("Truncated CryEngine payload");

        var span = data.Slice(Position, length);
        Position += length;
        return span;
    }

    public int Byte() => Take(BYTE_SIZE).Span[MIN_OFFSET];
    public int BigEndian() => BinaryPrimitives.ReadInt32BigEndian(Take(WORD_SIZE).Span);
    public int Integer()
    {
        var token = Byte();
        return Integer(token, token % VARINT_BASE);
    }

    public int Integer(int first, int value)
    {
        var token = first;
        Sequence.Repeat(data.Length - Position, () =>
        {
            if (token < VARINT_BASE)
                return false;

            token = Byte();
            value = checked(value * VARINT_BASE + token % VARINT_BASE);
            return true;
        });
        return value;
    }

    public string Text()
    {
        var length = data.Span[Position..].IndexOf((byte)TERMINATOR);
        if (length < MIN_OFFSET)
            throw new InvalidDataException("Unterminated CryEngine string");

        var value = Encoding.UTF8.GetString(Take(length).Span);
        Take(BYTE_SIZE);
        return value;
    }
}

internal static class CryStream
{
    private const short DEFAULT_VARIANT = 0;
    private const int FIRST_ENTRY = 0;
    private const int START = 0;
    private const int CONTENT_HASH_BYTES = sizeof(uint);
    public static IEnumerable<CryEntry> DefaultAssets(DiscAsset archive) => Open(archive)
        .GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase).Select(group => group.FirstOrDefault(e => e.Variant < DEFAULT_VARIANT) ?? group.First());

    private const int HEADER_BYTES = 4;
    private const int MAX_XML_DEPTH = 256;
    private const int FIRST_DEPTH = 0;
    private const int CHILD_DEPTH = 1;
    private static readonly byte[] MAGIC = "strm"u8.ToArray();
    private static readonly byte[] XML_MAGIC = "pbxml\0"u8.ToArray();

    public static CryEntry[] Open(DiscAsset asset)
    {
        using var stream = new MemoryStream(checked((int)asset.Bytes));
        asset.Copy(stream);
        var cursor = new CryCursor(stream.GetBuffer().AsMemory(FIRST_ENTRY, checked((int)stream.Length)));
        if (!cursor.Take(HEADER_BYTES).Span.SequenceEqual(MAGIC))
            throw new InvalidDataException($"Missing stream header for {asset.Path}");

        return Sequence.Unfold<CryEntry>(checked((int)stream.Length), () =>
        {
            if (cursor.End)
                return (false, null!);

            var packed = cursor.BigEndian();
            var raw = cursor.BigEndian();
            cursor.Take(CONTENT_HASH_BYTES);
            var variant = unchecked((short)cursor.BigEndian());
            if (packed < START || raw < START)
                throw new InvalidDataException("Negative archive entry size");

            var name = cursor.Text();
            var compressed = packed > START;
            return (true, new(name, raw, cursor.Take(compressed ? packed : raw), compressed, variant));
        }).ToArray();
    }

    public static XElement Xml(byte[] bytes)
    {
        var payload = _XmlPayload(bytes);
        return _XmlNode(payload);
    }

    public static (XElement Header, Lazy<XElement> Full)[] XmlRecords(byte[] bytes, params string[] path)
    {
        var records = new List<(XElement, Lazy<XElement>)>();
        Visit(_XmlPayload(bytes), FIRST_DEPTH);
        return records.ToArray();

        void Visit(ReadOnlyMemory<byte> data, int depth)
        {
            var cursor = new CryCursor(data);
            var (header, children) = _XmlHeader(cursor);
            if (header.Name.LocalName != path[depth])
                return;

            if (depth == path.Length - CHILD_DEPTH)
            {
                records.Add((header, new(() => _XmlNode(data))));
                return;
            }

            Sequence.Range(children, _ =>
            {
                var length = cursor.Integer();
                Visit(cursor.Take(length == FIRST_ENTRY ? data.Length - cursor.Position : length), depth + CHILD_DEPTH);
            });
        }
    }

    private static ReadOnlyMemory<byte> _XmlPayload(byte[] bytes) => bytes.AsSpan().StartsWith(XML_MAGIC)
        ? bytes.AsMemory(XML_MAGIC.Length) : throw new InvalidDataException("Missing packed binary XML signature");

    private static (XElement Header, int Children) _XmlHeader(CryCursor cursor)
    {
        var children = cursor.Integer();
        var attributes = cursor.Integer();
        var element = new XElement(cursor.Text());
        Sequence.Range(attributes, _ => element.SetAttributeValue(cursor.Text(), cursor.Text()));
        var text = cursor.Text();
        if (text.Length > START)
            element.Add(new XText(text));
        return (element, children);
    }

    private static XElement _XmlNode(ReadOnlyMemory<byte> data, int depth = FIRST_DEPTH)
    {
        if (depth > MAX_XML_DEPTH)
            throw new InvalidDataException("Packed XML nesting limit exceeded");

        var cursor = new CryCursor(data);
        var (element, children) = _XmlHeader(cursor);
        Sequence.Range(children, _ =>
        {
            var length = cursor.Integer();
            element.Add(_XmlNode(cursor.Take(length == FIRST_ENTRY ? data.Length - cursor.Position : length), depth + CHILD_DEPTH));
        });
        return cursor.End ? element : throw new InvalidDataException("Invalid packed XML sibling offset");
    }
}
