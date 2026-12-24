using System.Buffers.Binary;
using System.Text;

namespace Boom.Titles.Assets;

internal sealed class CriTable
{
    private readonly record struct Field(int Kind, int Offset, bool PerRow);
    private const int BASE = 8, SIZE = 4, ROW_OFFSET = 10, STRINGS = 12, BLOBS = 16, COLUMN_COUNT = 24, STRIDE = 26, ROW_COUNT = 28, HEADER = 32;
    private const int START = 0, BYTE = 1, SHORT = 2, WORD = 4, LONG = 8, GUID = 16, FIELD = 5, KIND_COUNT = 16;
    private const int U8 = 0, I8 = 1, U16 = 2, I16 = 3, U32 = 4, I32 = 5, TEXT = 10, BLOB = 11;
    private const int EMPTY_MODE = 1, CONSTANT = 3, ROW = 5;
    private static readonly int[] WIDTHS = [BYTE, BYTE, SHORT, SHORT, WORD, WORD, LONG, LONG, WORD, LONG, WORD, LONG, GUID];
    private static readonly byte[] MAGIC = "@UTF"u8.ToArray();
    private readonly ReadOnlyMemory<byte> _data;
    private readonly Dictionary<string, Field> _fields = new(StringComparer.Ordinal);
    private readonly int _rows, _strings, _blobs, _stride;
    public int Count { get; }

    public CriTable(ReadOnlyMemory<byte> input)
    {
        if (input.Length < HEADER || !input.Span.StartsWith(MAGIC))
            throw new InvalidDataException("Missing CRI UTF header.");

        var size = BinaryPrimitives.ReadUInt32BigEndian(input.Span[SIZE..]);
        if (size < HEADER - BASE || size > input.Length - BASE)
            throw new InvalidDataException("Truncated CRI UTF table.");

        _data = input[..(BASE + (int)size)];
        _rows = BASE + _Short(ROW_OFFSET);
        _strings = _Section(STRINGS);
        _blobs = _Section(BLOBS);
        _stride = _Short(STRIDE);
        Count = _Word(ROW_COUNT);
        if (Count < START || _rows < HEADER || _rows + (long)Count * _stride > _strings || _strings > _blobs)
            throw new InvalidDataException("Invalid CRI UTF sections.");

        _ReadColumns();
    }

    private void _ReadColumns()
    {
        var cursor = HEADER;
        var offset = START;
        var columns = _Short(COLUMN_COUNT);
        Enumerable.Range(START, columns).ToList().ForEach(_ =>
        {
            if (cursor > _rows - FIELD)
                throw new InvalidDataException("Truncated CRI column descriptor.");

            var flags = _data.Span[cursor];
            var name = _String(_Word(cursor + BYTE));
            var (kind, mode) = _ColumnType(flags);
            cursor += FIELD;
            var at = mode switch { ROW => offset, CONSTANT => cursor, _ => -BYTE };
            if (!_fields.TryAdd(name, new(kind, at, mode == ROW)))
                throw new InvalidDataException($"Duplicate CRI column {name}.");

            if (mode == ROW)
                offset += WIDTHS[kind];

            if (mode == CONSTANT)
                cursor += WIDTHS[kind];
        });
        if (cursor > _rows || offset != _stride)
            throw new InvalidDataException("Invalid CRI row layout.");
    }

    private static (int Kind, int Mode) _ColumnType(byte flags)
    {
        var kind = flags % KIND_COUNT;
        var mode = flags / KIND_COUNT;
        if (kind >= WIDTHS.Length || mode is not (EMPTY_MODE or CONSTANT or ROW))
            throw new InvalidDataException("Unsupported CRI column type.");

        return (kind, mode);
    }

    public int Number(int row, string column)
    {
        var (kind, at) = _At(row, column);
        if (kind is < U8 or > I32)
            throw new InvalidDataException($"Expected integer column {column}.");

        if (at < START)
            return START;

        return kind switch
        {
            U8 => _data.Span[at], I8 => (sbyte)_data.Span[at],
            U16 => _Short(at), I16 => BinaryPrimitives.ReadInt16BigEndian(_data.Span[at..]),
            _ => _Word(at)
        };
    }

    public string Text(int row, string column)
    {
        var (kind, at) = _At(row, column);
        if (kind != TEXT)
            throw new InvalidDataException($"Expected text column {column}.");

        return at < START ? string.Empty : _String(_Word(at));
    }

    public ReadOnlyMemory<byte> Blob(int row, string column)
    {
        var (kind, at) = _At(row, column);
        if (kind != BLOB)
            throw new InvalidDataException($"Expected binary column {column}.");

        if (at < START)
            return ReadOnlyMemory<byte>.Empty;

        var offset = _Word(at);
        var length = _Word(at + WORD);
        if (offset < START || length < START || offset > _data.Length - _blobs - length)
            throw new InvalidDataException($"Invalid CRI data extent for {column}.");

        return _data.Slice(_blobs + offset, length);
    }

    private (int, int) _At(int row, string column)
    {
        if (row < START || row >= Count || !_fields.TryGetValue(column, out var field))
            throw new InvalidDataException($"Missing CRI row {row} or column {column}.");

        return (field.Kind, field.PerRow ? _rows + _stride * row + field.Offset : field.Offset);
    }

    private string _String(int offset)
    {
        if (offset < START || offset >= _blobs - _strings)
            throw new InvalidDataException("Invalid CRI text offset.");

        var text = _data.Span.Slice(_strings + offset, _blobs - _strings - offset);
        var end = text.IndexOf(byte.MinValue);
        return end >= START ? Encoding.UTF8.GetString(text[..end]) : throw new InvalidDataException("Unterminated CRI string.");
    }

    private int _Section(int field)
    {
        var relative = _Word(field);
        return relative < START || relative > _data.Length - BASE ? throw new InvalidDataException("Invalid CRI section offset.") : BASE + relative;
    }

    private int _Word(int at) => BinaryPrimitives.ReadInt32BigEndian(_data.Span[at..]);
    private int _Short(int at) => BinaryPrimitives.ReadUInt16BigEndian(_data.Span[at..]);
}
