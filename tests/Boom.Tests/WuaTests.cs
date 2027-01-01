using Boom.Formats.Wiiu;
using System.Security.Cryptography;
using System.Text;
using ZstdSharp;
using static Boom.Tests.Check;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Boom.Tests;

internal static class WuaTests
{
    private sealed class Node(string name)
    {
        internal string Name { get; } = name;
        internal SortedDictionary<string, Node> Children { get; } = new(StringComparer.OrdinalIgnoreCase);
        internal uint NameOffset = int.MaxValue;
        internal int? Offset;
        internal int Size;
        internal int First;
    }

    private const int BLOCK = 65536, GROUP = 16, FOOTER = 144, START = 0, HEADER_SIZE = 6;
    private const string CODE = "/base/code/a", EMPTY = "/empty";
    private const int VERSION_FROM_END = 8, LENGTH_FROM_END = 16;
    private const string FOOTER_ERROR = "footer", VERSION_ERROR = "version", LENGTH_ERROR = "size";
    private const string SECTION_ERROR = "section", OFFSET_ERROR = "block table";
    private const string TREE_ERROR = "directory", RANGE_ERROR = "file range", DATA_ERROR = "compressed block";
    private const char SEPARATOR = '/';
    private const int TREE_FIELD = 48, NODE_BYTES = 16, FILE_OFFSET = 4, FILE_SIZE = 8;
    private const string FIRST = "/a", SECOND = "/b", THIRD = "/c";
    private const string CONFLICT = "conflicting file ranges", CASE_ONLY = "differ only in case";
    private const byte MARKER = 42;
    private const int SINGLE = 1, EMPTY_SIZE = 0, FIRST_FILE = 1, SECOND_FILE = 2, THIRD_FILE = 3;

    internal static void RepeatedFiles()
    {
        var path = Path.GetTempFileName();
        try
        {
            Write(path, (FIRST, [MARKER]), (SECOND, [MARKER]), (THIRD, []));
            var data = File.ReadAllBytes(path);
            var tree = checked((int)ReadInt64BigEndian(data.AsSpan(data.Length - FOOTER + TREE_FIELD)));
            Span<byte> Entry(int index) => data.AsSpan(tree + NODE_BYTES * index, NODE_BYTES);
            var first = Entry(FIRST_FILE);
            var second = Entry(SECOND_FILE);
            var third = Entry(THIRD_FILE);
            first.CopyTo(second);
            first.CopyTo(third);
            File.WriteAllBytes(path, data);
            using (var archive = new WuaArchive(path))
            {
                var file = archive.Files.Single();
                Equal(FIRST, file.Path);
                var buffer = new byte[SINGLE];
                Equal(SINGLE, archive.ReadAt(file, START, buffer));
                Equal(MARKER, buffer[START]);
            }

            WriteInt32BigEndian(third[FILE_OFFSET..], SINGLE);
            _RejectFile(path, data, CONFLICT);
            WriteInt32BigEndian(third[FILE_OFFSET..], START);
            WriteInt32BigEndian(third[FILE_SIZE..], EMPTY_SIZE);
            _RejectFile(path, data, CONFLICT);
            WriteInt32BigEndian(third[FILE_SIZE..], int.MaxValue);
            _RejectFile(path, data, RANGE_ERROR);
            WriteInt32BigEndian(first[FILE_SIZE..], EMPTY_SIZE);
            first.CopyTo(second);
            first.CopyTo(third);
            WriteInt32BigEndian(third[FILE_OFFSET..], SINGLE);
            File.WriteAllBytes(path, data);
            using var emptyArchive = new WuaArchive(path);
            Equal((long)EMPTY_SIZE, emptyArchive.Files.Single().Size);
        }
        finally { File.Delete(path); }
    }

    private static void _RejectFile(string path, byte[] data, string detail, bool readPayload = false)
    {
        File.WriteAllBytes(path, data);
        var message = string.Empty;
        try
        {
            using var archive = new WuaArchive(path);
            if (readPayload) archive.ReadAt(archive.Files.Single(f => f.Path == CODE), START, new byte[SINGLE]);
        }
        catch (InvalidDataException error) { message = error.Message; }

        Equal(true, message.Contains(detail, StringComparison.OrdinalIgnoreCase), (detail, message));
    }

    internal static void Archive()
    {
        const int blocks = 18, trailer = 10, seed = 123, longName = 130, firstByte = 1;
        const byte marker = 99;
        const string content = "/base/content/";
        const char accented = 'é';
        var path = Path.GetTempFileName();
        try
        {
            var payload = new byte[BLOCK * blocks + trailer];
            new Random(seed).NextBytes(payload.AsSpan(BLOCK - HEADER_SIZE, BLOCK));
            payload[^1] = marker;
            var longPath = content + new string(accented, longName);
            var header = Enumerable.Range(firstByte, HEADER_SIZE).Select(value => (byte)value).ToArray();
            Write(path, (CODE, header), (longPath, payload), (EMPTY, []));
            _Read(path, longPath, payload);
            _Corruption(path);
        }
        finally { File.Delete(path); }
    }

    private static void _Read(string path, string longPath, byte[] payload)
    {
        const int files = 3, eof = 0, lastByte = 1, reads = 32, readers = 4, step = BLOCK / 2;
        using var archive = new WuaArchive(path);
        Equal(files, archive.Files.Count);
        var file = archive.Files.Single(f => f.Path == longPath);
        Equal((long)HEADER_SIZE, file.Offset);
        var buffer = new byte[payload.Length];
        Equal(eof, archive.ReadAt(archive.Files.Single(f => f.Path == EMPTY), START, buffer));
        Equal(payload.Length, archive.ReadAt(file, START, buffer));
        Equal(true, payload.SequenceEqual(buffer));
        Equal(eof, archive.ReadAt(file, payload.Length, buffer));
        Equal(lastByte, archive.ReadAt(file, payload.Length - lastByte, buffer));
        Equal(payload[^1], buffer[START]);
        Parallel.For(START, reads, new ParallelOptions { MaxDegreeOfParallelism = readers }, i =>
        {
            var start = i * step;
            var data = new byte[BLOCK + HEADER_SIZE];
            Equal(data.Length, archive.ReadAt(file, start, data));
            Equal(true, data.AsSpan().SequenceEqual(payload.AsSpan(start, data.Length)));
        });
    }

    private static void _Corruption(string path)
    {
        const int records = 16, names = 32, firstChild = 4, root = 0;
        const int emptyFile = 2, sizeHigh = 12;
        var source = File.ReadAllBytes(path);
        var footer = source.Length - FOOTER;
        int Start(int section) => checked((int)ReadInt64BigEndian(source.AsSpan(footer + section)));
        var tree = Start(TREE_FIELD);
        void Reject(string detail, Action<byte[]> change)
        {
            var data = source.ToArray();
            change(data);
            _RejectFile(path, data, detail, readPayload: detail == DATA_ERROR);
        }

        Reject(FOOTER_ERROR, data => data[^1]++);
        Reject(VERSION_ERROR, data => data[^VERSION_FROM_END]++);
        Reject(LENGTH_ERROR, data => data[^LENGTH_FROM_END]++);
        Reject(SECTION_ERROR, data => data[footer + records] = byte.MaxValue);
        Reject(OFFSET_ERROR, data => data[Start(records)]++);
        _NameErrors(Start(names), tree, Reject);
        Reject(TREE_ERROR, data => WriteInt32BigEndian(data.AsSpan(tree + firstChild), root));
        Reject(RANGE_ERROR, data => data[tree + emptyFile * NODE_BYTES + sizeHigh] = byte.MaxValue);
        Reject(DATA_ERROR, data => data[START]++);
    }

    private static void _NameErrors(int names, int tree, Action<string, Action<byte[]>> reject)
    {
        const int prefixBytes = 1;
        const byte emptyLength = 0, oneCharacter = 1, extended = 128;
        const byte control = 9, dot = (byte)'.', colon = (byte)':';
        const string offset = "name offset", length = "name length", empty = "empty name", truncated = "truncated name";
        const string dots = "dot entry", nonprinting = "control character", separator = "path separator", drive = "colon";
        const string repeated = "duplicate path";
        var first = names + prefixBytes;
        var last = tree - names - prefixBytes;
        void Reference(byte[] data, int index) => WriteInt32BigEndian(data.AsSpan(tree + NODE_BYTES), index);
        void Duplicate(byte[] data, bool changeCase)
        {
            var bytes = prefixBytes + data[names];
            var second = names + bytes;
            data.AsSpan(names, bytes).CopyTo(data.AsSpan(second));
            if (!changeCase) return;

            data[second + prefixBytes] = (byte)char.ToUpperInvariant((char)data[first]);
        }

        reject(offset, data => Reference(data, tree - names));
        reject(length, data => { Reference(data, last); data[names + last] = extended; });
        reject(empty, data => data[names] = emptyLength);
        reject(truncated, data => { Reference(data, last); data[names + last] = oneCharacter; });
        reject(dots, data => { data[names] = oneCharacter; data[first] = dot; });
        reject(nonprinting, data => data[first] = control);
        reject(separator, data => data[first] = (byte)SEPARATOR);
        reject(drive, data => data[first] = colon);
        reject(repeated, data => Duplicate(data, false));
        reject(CASE_ONLY, data => Duplicate(data, true));
    }

    internal static void Write(string path, params (string Path, byte[] Data)[] entries)
    {
        const int alignment = 8, digest = 96, reserved = 0;
        const uint fileFlag = 0x80000000u, version = 0x61bf3a01, magic = 0x169f52d6;
        var root = new Node(string.Empty);
        using var contents = new MemoryStream();
        Array.ForEach(entries, entry =>
        {
            var parts = entry.Path.Split(SEPARATOR, StringSplitOptions.RemoveEmptyEntries);
            var node = parts.Aggregate(root, (parent, part) =>
            {
                if (parent.Children.TryGetValue(part, out var child)) return child;

                return parent.Children[part] = new Node(part);
            });
            node.Offset = (int)contents.Position;
            node.Size = entry.Data.Length;
            contents.Write(entry.Data);
        });

        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        void Word(uint value) => writer.Write(ReverseEndianness(value));
        void Long(long value) => writer.Write(ReverseEndianness(value));
        var blocks = _Blocks(contents, output);
        var end = output.Position;
        writer.Write(new byte[(alignment - end % alignment) % alignment]);
        var records = output.Position;
        var groups = (blocks.Count - 1 + GROUP - 1) / GROUP;
        Enumerable.Range(START, groups).ToList().ForEach(group =>
        {
            var first = group * GROUP;
            Long(blocks[first]);
            Enumerable.Range(first, GROUP).ToList().ForEach(i =>
            {
                var value = i + 1 < blocks.Count ? blocks[i + 1] - blocks[i] - 1 : reserved;
                writer.Write(ReverseEndianness((ushort)value));
            });
        });

        var names = output.Position;
        var nodes = _Names(root, output);
        var tree = output.Position;
        nodes.ForEach(node =>
        {
            Word(node.Offset.HasValue ? node.NameOffset + fileFlag : node.NameOffset);
            Word((uint)(node.Offset ?? node.First));
            Word((uint)(node.Offset.HasValue ? node.Size : node.Children.Count));
            Word(reserved);
        });

        var footer = output.Position;
        Long(START);
        Long(end);
        Long(records);
        Long(names - records);
        Long(names);
        Long(tree - names);
        Long(tree);
        Long(footer - tree);
        Long(footer);
        Long(reserved);
        Long(footer);
        Long(reserved);
        writer.Write(new byte[SHA256.HashSizeInBytes]);
        Long(footer + FOOTER);
        Word(version);
        Word(magic);
        var bytes = output.ToArray();
        SHA256.HashData(bytes).CopyTo(bytes, (int)footer + digest);
        File.WriteAllBytes(path, bytes);
    }

    private static List<long> _Blocks(MemoryStream contents, MemoryStream output)
    {
        contents.SetLength(Math.Max(BLOCK, (contents.Length + BLOCK - 1) / BLOCK * BLOCK));
        using var compressor = new Compressor();
        List<long> blocks = [START];
        Enumerable.Range(START, (int)(contents.Length / BLOCK)).ToList().ForEach(index =>
        {
            var chunk = contents.GetBuffer().AsSpan(index * BLOCK, BLOCK);
            var packed = compressor.Wrap(chunk);
            output.Write(packed.Length < BLOCK ? packed : chunk);
            blocks.Add(output.Position);
        });
        return blocks;
    }

    private static List<Node> _Names(Node root, Stream output)
    {
        const int codePage = 1252, extended = 128;
        var start = output.Position;
        List<Node> nodes = [root];
        void VisitLevel(int first)
        {
            var next = nodes.Count;
            nodes.GetRange(first, next - first).ForEach(parent =>
            {
                parent.First = nodes.Count;
                nodes.AddRange(parent.Children.Values);
            });
            if (next == nodes.Count) return;

            VisitLevel(next);
        }

        VisitLevel(START);
        nodes.ForEach(node =>
        {
            if (node == root) return;

            node.NameOffset = (uint)(output.Position - start);
            var bytes = CodePagesEncodingProvider.Instance.GetEncoding(codePage)!.GetBytes(node.Name);
            if (bytes.Length >= extended)
            {
                output.WriteByte((byte)(extended + bytes.Length % extended));
                output.WriteByte((byte)(bytes.Length / extended));
            }
            else output.WriteByte((byte)bytes.Length);

            output.Write(bytes);
        });
        return nodes;
    }
}
