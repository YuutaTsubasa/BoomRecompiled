using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Boom.Wiiu.Gpu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static partial class ShaderTests
{
    private static readonly byte[] FILE_MAGIC = "Gfx2"u8.ToArray(), BLOCK_MAGIC = "BLK{"u8.ToArray();

    internal static void Gx2Variants()
    {
        const int header = 32, type = 16, size = 20, word = sizeof(uint), version = 8;
        const int registerBytes = 0xA4, registerStart = 2 * header, metadata = registerBytes + word;
        const int body = registerStart + metadata, code = body + header, words = 256, bytes = words * word;
        const int registers = registerBytes / word, psInputs = 4, singleInput = 1, noInputs = 0;
        const int firstByte = 0, missingByte = 1, changed = 1, registerCount = 1, invalidLength = -1, invalidOrigin = -1;
        const int pixelInfo = 6, pixelProgram = 7, major = 7, origin = header, gap = 9;
        const int headerLimit = 512, oversized = 4097, mesh = 4, slot = 8, shortCode = bytes - slot;
        const uint alternate = 11, distant = 101;
        var pair = _Gx2();
        Equal(false, GfdVariants.Eligible(pair));
        pair.PsRegs = new uint[registers];
        pair.PsRegs[psInputs] = singleInput;
        pair.PsCode = new uint[words];
        Equal(true, GfdVariants.Eligible(pair));

        pair.PsCode = new uint[oversized];
        Equal(false, GfdVariants.Eligible(pair));
        pair.PsCode = new uint[words];
        pair.PsRegs[psInputs] = mesh;
        Equal(false, GfdVariants.Eligible(pair));
        pair.VsCode = new uint[words];
        Equal(true, GfdVariants.Eligible(pair));
        pair.PsRegs[psInputs] = singleInput;

        var block = new byte[code + bytes];
        void Write(int position, int value) => BinaryPrimitives.WriteInt32BigEndian(block.AsSpan(position), value);
        void Block(int offset, int kind, int length)
        {
            BLOCK_MAGIC.CopyTo(block, offset);
            Write(offset + word, header);
            Write(offset + type, kind);
            Write(offset + size, length);
        }

        FILE_MAGIC.CopyTo(block, firstByte);
        Write(word, header);
        Write(version, major);
        Block(header, pixelInfo, metadata);
        Write(registerStart, registerCount);
        Write(registerStart + psInputs * word, singleInput);
        Write(registerStart + registerBytes, bytes);
        Block(body, pixelProgram, bytes);

        var active = block[body..];
        uint[]? Find() => GfdVariants.Nearest([.. active, .. block], origin, pair);
        Equal(true, Find() == null);
        MemoryMarshal.Write(block.AsSpan(code), alternate);
        Equal(alternate, Find()!.First());

        var noise = Enumerable.Repeat(FILE_MAGIC, headerLimit).SelectMany(magic => magic).ToArray();
        Equal(true, GfdVariants.Nearest([.. active, .. noise, .. block], origin, pair) == null);
        Equal(alternate, GfdVariants.Nearest([.. active, .. noise[word..], .. block], origin, pair)!.First());

        var before = (byte[])block.Clone();
        MemoryMarshal.Write(before.AsSpan(code), distant);
        byte[] archive = [.. before, .. new byte[gap], .. active, .. block];
        var middle = before.Length + gap + origin;
        Equal(alternate, GfdVariants.Nearest(archive, middle, pair)!.First());
        archive[middle] = changed;
        Equal(true, GfdVariants.Nearest(archive, middle, pair) == null);
        Equal(true, GfdVariants.Nearest(archive, invalidOrigin, pair) == null);
        Equal(true, GfdVariants.Nearest(archive, int.MaxValue, pair) == null);
        Equal(true, GfdVariants.Nearest(archive, firstByte, pair) == null);
        BinaryPrimitives.WriteInt32BigEndian(active.AsSpan(type), pixelInfo);
        Equal(true, Find() == null);
        BinaryPrimitives.WriteInt32BigEndian(active.AsSpan(type), pixelProgram);
        BinaryPrimitives.WriteInt32BigEndian(active.AsSpan(size), shortCode);
        Equal(true, Find() == null);
        BinaryPrimitives.WriteInt32BigEndian(active.AsSpan(size), bytes);
        Equal(alternate, Find()!.First());
        pair.PsRegs = [];
        Equal(false, GfdVariants.Eligible(pair));
        Equal(true, Find() == null);
        pair.PsRegs = new uint[registers];
        pair.PsRegs[psInputs] = singleInput;
        Write(registerStart + psInputs * word, noInputs);
        Equal(true, Find() == null);
        Write(registerStart + psInputs * word, singleInput);
        Write(body + size, shortCode);
        Equal(true, Find() == null);
        Write(registerStart + registerBytes, shortCode);
        Equal(alternate, Find()!.First());
        Write(registerStart + registerBytes, bytes);
        Write(body + size, int.MaxValue);
        Equal(true, Find() == null);
        Write(body + size, bytes);
        Write(header + size, invalidLength);
        Equal(true, Find() == null);
        Write(header + size, metadata);
        block = block[..^missingByte];
        Equal(true, Find() == null);
    }
}
