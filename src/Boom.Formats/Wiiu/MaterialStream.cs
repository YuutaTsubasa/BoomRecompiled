using System.Buffers.Binary;
using System.Text;
using static Boom.Formats.Wiiu.StreamOverrides;

namespace Boom.Formats.Wiiu;

internal sealed class MaterialStream(FstFile original, MaterialStream.Read read, StreamOverrides? resources = null)
{
    internal delegate int Read(FstFile file, long position, Span<byte> destination);
    private readonly record struct Change(long Start, long Resume, byte[] Bytes)
    {
        internal long End => Start + Bytes.Length;
        internal long Delta => End - Resume;
    }
    private const int FIRST = 0, NEXT = 1, WORD = sizeof(int), VARIANT = 14;
    private const int WINDOW = 32768, MAX_ENTRIES = 262144;
    private const int MAX_PAYLOAD = 1024 * 1024, MAX_TOTAL = 32 * MAX_PAYLOAD;
    private const string INVALID = "Invalid level stream or replacement exceeds the size limit.";
    private readonly HashSet<Asset> _matched = [];
    private List<Change> _changes = [];
    private long _difference;
    private int _used;

    internal FstFile File => original with { Size = original.Size + _difference };

    internal void Scan(IReadOnlyDictionary<string, MaterialOverride> materials, Action<string> report)
    {
        var buffer = new byte[WINDOW];
        var length = read(original, FIRST, buffer);
        if (!buffer.AsSpan(FIRST, length).StartsWith(MAGIC)) return;

        if (length == MAGIC.Length) return;

        if (length < MAGIC.Length + HEADER) throw new InvalidDataException(INVALID);

        var tag = BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(MAGIC.Length + TAG));
        long start = FIRST, offset = MAGIC.Length;
        bool Done(int index)
        {
            if (offset == original.Size) return true;

            if (offset - start + HEADER + MAX_NAME > length)
            {
                start = offset;
                length = read(original, offset, buffer);
            }

            var skip = (int)(offset - start);
            offset = _Entry(offset, buffer.AsSpan(skip, length - skip), materials, report);
            return false;
        }

        if (!Enumerable.Range(FIRST, MAX_ENTRIES).Any(Done) && offset != original.Size)
            throw new InvalidDataException(INVALID);

        if (resources == null || _matched.Count == FIRST) return;

        _InsertTextures(resources.Extras(_matched), tag, report);
    }

    private void _InsertTextures(IEnumerable<Asset> extras, ushort tag, Action<string> report)
    {
        var prefix = new List<Change>();
        long added = FIRST;
        extras.ToList().ForEach(asset =>
        {
            var header = asset.NewHeader(tag);
            prefix.Add(new Change(MAGIC.Length + added, MAGIC.Length, header));
            added += header.Length;
            var bytes = asset.Data.Value.Bytes;
            prefix.Add(new Change(MAGIC.Length + added, MAGIC.Length, bytes));
            added += bytes.Length;
            report(asset.Name);
        });

        if (added == FIRST) return;

        _changes = [.. prefix, .. _changes.Select(change => change with { Start = change.Start + added })];
        _difference += added;
    }

    private long _Entry(long offset, ReadOnlySpan<byte> bytes, IReadOnlyDictionary<string, MaterialOverride> materials,
        Action<string> report)
    {
        if (bytes.Length < HEADER) throw new InvalidDataException(INVALID);

        var stored = BinaryPrimitives.ReadInt32BigEndian(bytes);
        var raw = BinaryPrimitives.ReadInt32BigEndian(bytes[WORD..]);
        var variant = BinaryPrimitives.ReadInt16BigEndian(bytes[VARIANT..]);
        var end = bytes[HEADER..].IndexOf((byte)FIRST);
        if (stored < FIRST || raw < FIRST || end is < FIRST or >= MAX_NAME) throw new InvalidDataException(INVALID);

        var header = HEADER + end + NEXT;
        var size = stored == FIRST ? raw : stored;
        var resume = checked(offset + header + size);
        if (resume > original.Size) throw new InvalidDataException(INVALID);

        var name = Encoding.UTF8.GetString(bytes.Slice(HEADER, end));
        if (resources?.Find(name, variant) is { } asset)
        {
            _Change(offset, offset + header, asset.UpdateHeader(bytes[..header].ToArray()));
            _Change(offset + header, resume, asset.Data.Value.Bytes);
            _matched.Add(asset);
            report(name);
            return resume;
        }

        if (variant > FIRST || !materials.TryGetValue(name, out var material)) return resume;

        if (size > MAX_PAYLOAD) throw new InvalidDataException(INVALID);

        var data = new byte[size];
        if (read(original, offset + header, data) != size) throw new EndOfStreamException(INVALID);

        var payload = material.Apply(new CryEntry(name, raw, data, stored != FIRST, variant));
        if (payload == null) return resume;

        _Replace(offset, resume, bytes[..header], payload);
        report(name);
        return resume;
    }

    private void _Replace(long offset, long resume, ReadOnlySpan<byte> header, byte[] payload)
    {
        _used = checked(_used + header.Length + payload.Length);
        if (_used > MAX_TOTAL) throw new InvalidDataException(INVALID);

        var data = new byte[header.Length + payload.Length];
        header.CopyTo(data);
        BinaryPrimitives.WriteInt32BigEndian(data, FIRST);
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(WORD), payload.Length);
        payload.CopyTo(data, header.Length);
        _Change(offset, resume, data);
    }

    private void _Change(long offset, long resume, byte[] data)
    {
        _changes.Add(new Change(offset + _difference, resume, data));
        _difference += data.Length - (resume - offset);
    }

    internal int ReadAt(long position, Span<byte> destination)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(position);
        if (position >= File.Size || destination.IsEmpty) return FIRST;

        var count = (int)Math.Min(destination.Length, File.Size - position);
        _ReadRange(position, destination[..count], FIRST, _changes.Count);
        return count;
    }

    private void _ReadRange(long position, Span<byte> target, int first, int limit)
    {
        if (first == limit)
        {
            var delta = first == FIRST ? FIRST : _changes[first - NEXT].Delta;
            if (read(original, position - delta, target) != target.Length) throw new EndOfStreamException(INVALID);

            return;
        }

        const int halves = 2;
        var middle = first + (limit - first) / halves;
        var change = _changes[middle];
        var left = (int)Math.Clamp(change.Start - position, FIRST, target.Length);
        var right = (int)Math.Clamp(change.End - position, FIRST, target.Length);
        if (left > FIRST) _ReadRange(position, target[..left], first, middle);
        if (right > left)
            change.Bytes.AsSpan((int)(position + left - change.Start), right - left).CopyTo(target[left..]);
        if (right == target.Length) return;

        _ReadRange(position + right, target[right..], middle + NEXT, limit);
    }
}
