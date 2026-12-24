using Boom.Formats.Ctr;
using static System.Buffers.Binary.BinaryPrimitives;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class FormatTests
{
    private static readonly byte[] LITERALS = "abc"u8.ToArray();
    private static readonly byte[] REPEATED = "abcabcabcabcabcabcabc"u8.ToArray();

    internal static void BackwardCompression()
    {
        const byte prefix = 42, lengthCode = 0xF0, referenceAfterThreeLiterals = 0x10;
        const int packedLength = 15, copyStart = 2, literalsStart = 3, flags = 6, footer = 7;
        const int extraSizeOffset = footer + sizeof(uint), prefixLength = 1;
        const uint footerAndCompressedSize = 0x0800000E, expansion = 7;
        var input = new byte[packedLength];
        input[0] = prefix;
        input[copyStart] = lengthCode;
        LITERALS.CopyTo(input, literalsStart);
        input[flags] = referenceAfterThreeLiterals;
        WriteUInt32LittleEndian(input.AsSpan(footer), footerAndCompressedSize);
        WriteUInt32LittleEndian(input.AsSpan(extraSizeOffset), expansion);
        var output = Blz.Decompress(input);
        Equal(prefix, output[0]);
        Equal(true, output.AsSpan(prefixLength).SequenceEqual(REPEATED));
    }

    internal static void StreamBoundaries()
    {
        const int start = 2, length = 4, offset = 1, size = 2, eof = -1;
        const int first = 11, second = 12, parentFirst = 10;
        const int finalByte = -1, remaining = 1;
        byte[] bytes = new byte[start + length + 1];
        bytes[start] = parentFirst;
        bytes[start + offset] = first;
        bytes[start + offset + 1] = second;
        using var source = new MemoryStream(bytes);
        using var parent = new SubStream(source, start, length);
        using var child = parent.Slice(offset, size);
        Equal(first, child.ReadByte());
        Equal(parentFirst, parent.ReadByte());
        Equal(second, child.ReadByte());
        Equal(eof, child.ReadByte());
        child.Seek(finalByte, SeekOrigin.End);
        var buffer = new byte[size];
        Equal(remaining, child.Read(buffer));
        Equal(second, (int)buffer[0]);
        Equal((long)offset, parent.Position);
    }
}
