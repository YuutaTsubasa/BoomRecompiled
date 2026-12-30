using System.Buffers.Binary;
using System.Text;
using Boom.Formats.Wiiu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal sealed class StreamFixture(string path, byte[] data) : WiiUContent
{
    internal readonly record struct Entry(string Name, string Text, short Variant = 0, bool Compressed = false);

    private static readonly byte[] MAGIC = "strm"u8.ToArray();
    private const int START = 0, BYTE_COUNT = 1, HEADER = 16, VARIANT = 14, WINDOW = 13, WORD = sizeof(int);

    public override IReadOnlyList<FstFile> Files { get; } = [new(path, START, data.Length, START, START)];

    public override int ReadAt(FstFile file, long position, Span<byte> destination)
    {
        var count = (int)Math.Clamp(data.Length - position, START, destination.Length);
        if (count > START) data.AsSpan((int)position, count).CopyTo(destination);
        return count;
    }

    public override void Dispose() { }

    internal static byte[] Pack(params Entry[] entries)
    {
        using var output = new MemoryStream();
        output.Write(MAGIC);
        Array.ForEach(entries, entry =>
        {
            var bytes = Encoding.UTF8.GetBytes(entry.Text);
            var header = new byte[HEADER];
            if (entry.Compressed) BinaryPrimitives.WriteInt32BigEndian(header, bytes.Length + BYTE_COUNT);
            BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(WORD), bytes.Length);
            BinaryPrimitives.WriteInt16BigEndian(header.AsSpan(VARIANT), entry.Variant);
            output.Write(header);
            output.Write(Encoding.UTF8.GetBytes(entry.Name));
            output.WriteByte(START);
            if (entry.Compressed) output.WriteByte((byte)bytes.Length);
            output.Write(bytes);
        });
        return output.ToArray();
    }

    internal static byte[] ReadAndCheckRanges(WiiUContent content)
    {
        var file = content.Files.Single();
        using var copy = new MemoryStream();
        content.CopyTo(file, copy);
        Equal(content.Resolve(file).Size, copy.Length);
        var bytes = copy.ToArray();
        var buffer = new byte[WINDOW];
        Enumerable.Range(START, bytes.Length + BYTE_COUNT).Reverse().ToList().ForEach(offset =>
        {
            var count = content.ReadAt(file, offset, buffer);
            Equal(Math.Min(WINDOW, bytes.Length - offset), count, offset);
            Equal(true, bytes.AsSpan(offset, count).SequenceEqual(buffer.AsSpan(START, count)), offset);
        });
        return bytes;
    }

    internal static void CheckEntries(byte[] data, params Entry[] expected)
    {
        var cursor = new CryCursor(data);
        Equal(true, cursor.Take(MAGIC.Length).Span.SequenceEqual(MAGIC));
        var remaining = expected.ToDictionary(item => (item.Name, item.Variant), item => item.Text);
        Array.ForEach(expected, _ =>
        {
            var packed = cursor.BigEndian();
            var raw = cursor.BigEndian();
            cursor.Take(WORD);
            var variant = unchecked((short)cursor.BigEndian());
            var name = cursor.Text().ToLowerInvariant();
            var entry = new CryEntry(name, raw, cursor.Take(packed > START ? packed : raw), packed > START, variant);
            Equal(true, remaining.Remove((name, variant), out var value), name);
            Equal(value, Encoding.UTF8.GetString(entry.Decode()), name);
        });
        Equal(true, cursor.End);
    }
}
