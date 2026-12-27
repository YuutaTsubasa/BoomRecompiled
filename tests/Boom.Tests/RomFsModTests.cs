using System.Buffers.Binary;
using System.Text;
using Boom.Formats.Ctr;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class RomFsModTests
{
    private const int LEVEL = 0x100, DIRECTORIES = 0x28, FILES = 0x60, DATA = 0x100;
    private const int START = 0, ENTRY = 0x24, ALIGNMENT = 16, FILE_COUNT = 4, ORIGINAL_SIZE = 3;
    private const int THIRD_ENTRY = ENTRY * 2, FOURTH_ENTRY = ENTRY * 3;
    private const int POSITION = 8, LENGTH = 16;
    private const string ORIGINAL = "old", LONG = "a replacement longer than the original", SHORT = "x";
    private const string FIRST = "romfs/d/a", SECOND = "romfs/D/B", EMPTY = "romfs/d/c";
    private const string MISSING = "romfs/d/e", OUTSIDE = "content/d/d";

    internal static void RomFsReplacements()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [FIRST] = _Asset(root, LONG),
                [SECOND] = _Asset(root, SHORT),
                [EMPTY] = _Asset(root, string.Empty),
                [MISSING] = _Asset(root, SHORT),
                [OUTSIDE] = _Asset(root, LONG)
            };
            var bytes = _Image();
            var original = bytes.ToArray();
            using var input = new MemoryStream(bytes, writable: false);
            using var partition = new SubStream(input, START, bytes.Length);
            var rom = new RomFs(partition, files);
            Equal(FILE_COUNT, rom.Files.Count);
            using var view = rom.Level3;
            Equal(false, view.CanWrite);
            var read = new byte[view.Length];
            Equal(read.Length, view.Read(read));
            Equal(START, view.Read(read));
            _CheckFile(read, START, LONG);
            _CheckFile(read, ENTRY, SHORT);
            _CheckFile(read, THIRD_ENTRY, string.Empty);
            _CheckFile(read, FOURTH_ENTRY, ORIGINAL);
            _CheckSlices(view, read);
            Equal(true, original.AsSpan().SequenceEqual(bytes));
            var vanilla = new RomFs(partition);
            Equal(ORIGINAL, Encoding.ASCII.GetString(vanilla.Read(vanilla.Files.First())));
            using var unmodified = vanilla.Level3;
            Equal(bytes.Length - LEVEL, unmodified.Read(read));
            Equal(true, original.AsSpan(LEVEL).SequenceEqual(read.AsSpan(START, bytes.Length - LEVEL)));
        }
        finally { root.Delete(true); }
    }

    private static string _Asset(DirectoryInfo root, string content)
    {
        var path = Path.Combine(root.FullName, Path.GetRandomFileName());
        File.WriteAllBytes(path, Encoding.ASCII.GetBytes(content));
        return path;
    }

    private static void _CheckFile(byte[] view, int index, string value)
    {
        var record = view.AsSpan(FILES + index);
        var offset = BinaryPrimitives.ReadInt64LittleEndian(record[POSITION..]);
        var size = BinaryPrimitives.ReadInt64LittleEndian(record[LENGTH..]);
        Equal((long)value.Length, size);
        Equal((long)START, offset % ALIGNMENT);
        Equal(value, Encoding.ASCII.GetString(view.AsSpan(DATA + (int)offset, (int)size)));
    }

    private static void _CheckSlices(Stream view, byte[] bytes)
    {
        const int portion = 23;
        var buffer = new byte[portion];
        Enumerable.Range(START, bytes.Length).Reverse().ToList().ForEach(index =>
        {
            view.Seek(index - view.Length, SeekOrigin.End);
            var count = view.Read(buffer);
            Equal(Math.Min(portion, bytes.Length - index), count);
            Equal(true, bytes.AsSpan(index, count).SequenceEqual(buffer.AsSpan(START, count)));
        });
    }

    private static byte[] _Image()
    {
        const uint magic = 0x43465649, blockExponent = 8, none = uint.MaxValue;
        const int exponent = 0x4C, dirs = 0x0C, dirSize = 0x10, files = 0x1C, fileSize = 0x20, content = 0x24;
        const int child = 0x18, next = 4, firstDir = 8, firstFile = 12, nameBytes = 2, nameChars = 1;
        const int dirNameSize = 0x14, dirName = 0x18, fileNameSize = 0x1C, fileName = 0x20;
        const string folder = "d", names = "abcd";
        var image = new byte[LEVEL + DATA + ALIGNMENT * FILE_COUNT];
        void Set(int field, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(field), value);
        Set(START, magic);
        Set(exponent, blockExponent);
        Set(LEVEL + dirs, DIRECTORIES);
        Set(LEVEL + dirSize, FILES - DIRECTORIES);
        Set(LEVEL + files, FILES);
        Set(LEVEL + fileSize, ENTRY * FILE_COUNT);
        Set(LEVEL + content, DATA);
        Set(LEVEL + DIRECTORIES + firstDir, child);
        Set(LEVEL + DIRECTORIES + firstFile, none);
        Set(LEVEL + DIRECTORIES + child + next, none);
        Set(LEVEL + DIRECTORIES + child + firstDir, none);
        Set(LEVEL + DIRECTORIES + child + dirNameSize, nameBytes);
        Encoding.Unicode.GetBytes(folder, image.AsSpan(LEVEL + DIRECTORIES + child + dirName));
        Enumerable.Range(START, FILE_COUNT).ToList().ForEach(index =>
        {
            var entry = LEVEL + FILES + index * ENTRY;
            Set(entry + next, index + 1 == FILE_COUNT ? none : (uint)((index + 1) * ENTRY));
            Set(entry + POSITION, (uint)(index * ALIGNMENT));
            Set(entry + LENGTH, ORIGINAL_SIZE);
            Set(entry + fileNameSize, nameBytes);
            Encoding.Unicode.GetBytes(names.AsSpan(index, nameChars), image.AsSpan(entry + fileName));
            Encoding.ASCII.GetBytes(ORIGINAL, image.AsSpan(LEVEL + DATA + ALIGNMENT * index));
        });
        return image;
    }
}
