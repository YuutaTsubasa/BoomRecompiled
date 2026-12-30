using System.Buffers.Binary;
using System.Text;

namespace Boom.Formats.Wiiu;

public sealed class CryEntry(string name,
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

    internal static void Repeat(int count, Func<bool> next)
    {
        if (Enumerable.Range(START, count).All(_ => next()) && next())
            throw new InvalidDataException("Reader exceeded its byte budget.");
    }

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
        CryEntry.Repeat(Storage.Length, () =>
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
        CryEntry.Repeat(length, () =>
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

public sealed class CryCursor(ReadOnlyMemory<byte> data)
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
        CryEntry.Repeat(data.Length - Position, () =>
        {
            if (token < VARINT_BASE)
                return false;

            token = Byte();
            value = checked(value * VARINT_BASE + token % VARINT_BASE);
            return true;
        });
        return value;
    }

    internal ReadOnlyMemory<byte> Terminated(int limit)
    {
        var available = Math.Min(data.Length - Position, limit);
        var length = data.Span.Slice(Position, available).IndexOf((byte)TERMINATOR);
        if (length < MIN_OFFSET) throw new InvalidDataException("Unterminated CryEngine string");

        var bytes = Take(length);
        Take(BYTE_SIZE);
        return bytes;
    }

    public string Text() => Encoding.UTF8.GetString(Terminated(data.Length).Span);
}
