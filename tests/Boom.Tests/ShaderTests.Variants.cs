using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Boom.Wiiu.Gpu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static partial class ShaderTests
{
    private static readonly byte[] FILE_MAGIC = "Gfx2"u8.ToArray(), BLOCK_MAGIC = "BLK{"u8.ToArray();

    internal static void Gx2StagePreparation()
    {
        const int header = 32, type = 16, size = 20, word = sizeof(uint), version = 8;
        const int vertex = 3, program = 5, major = 7, start = 0, prefix = 11;
        const int registers = header * 2, registerBytes = 208, metadata = 2204, bytes = 1024;
        const int body = registers + metadata, code = body + header, missing = 1;
        const int input = 5, outputs = 4, pixelBytes = 1440, textureCount = 1;
        const uint packedOutputs = 0xFF020100, unused = 0, firstInput = 0, middleInput = 1, lastInput = 2, inputCount = 3;
        const uint different = 1;
        var pair = _Gx2();
        pair.VsRegs[outputs] = packedOutputs;
        pair.PsRegs = [unused, unused, unused, unused, inputCount, firstInput, middleInput, lastInput];
        Array.Resize(ref pair.PsCode, pixelBytes / word);
        var block = new byte[code + bytes];
        void Write(int position, int value) => BinaryPrimitives.WriteInt32BigEndian(block.AsSpan(position), value);
        FILE_MAGIC.CopyTo(block, start);
        Write(word, header);
        Write(version, major);
        BLOCK_MAGIC.CopyTo(block, header);
        Write(header + word, header);
        Write(header + type, vertex);
        Write(header + size, metadata);
        BinaryPrimitives.ReverseEndianness(pair.VsRegs, MemoryMarshal.Cast<byte, uint>(block.AsSpan(registers, registerBytes)));
        Write(registers + registerBytes, bytes);
        BLOCK_MAGIC.CopyTo(block, body);
        Write(body + word, header);
        Write(body + type, program);
        Write(body + size, bytes);
        MemoryMarshal.AsBytes(pair.VsCode.AsSpan()).CopyTo(block.AsSpan(code));
        var queue = new Queue<GfdVariants.Mesh>();
        byte[] packed = [.. new byte[prefix], .. block];
        GfdVariants.FindMeshes(packed, prefix, queue);
        GfdVariants.FindMeshes(block.AsSpan(start, block.Length - missing), block.Length, queue);
        Write(header + size, int.MaxValue);
        GfdVariants.FindMeshes(block, block.Length, queue);
        Write(header + size, metadata);
        Write(registers + registerBytes, bytes - word);
        GfdVariants.FindMeshes(block, block.Length, queue);
        Equal(start, queue.Count);

        GfdVariants.FindMeshes(packed, packed.Length, queue);
        var candidate = queue.Single();
        Equal(false, candidate.Fragment);
        var expected = ShaderDecompiler.Translate(pair);
        Equal(expected.Vs, ShaderDecompiler.PredictVertex(candidate, pair.Attribs)!);
        var pixel = new GfdVariants.Mesh(pair.PsRegs, pair.PsCode, GfdVariants.MeshLayout.Fragment, textureCount);
        Equal(expected.Ps, ShaderDecompiler.PredictPixel(pixel, false)!);
        Equal(true, ShaderDecompiler.PredictPixel(pixel with { InterfaceSize = start }, false) == null);
        Equal(true, ShaderDecompiler.PredictVertex(candidate with { InterfaceSize = start }, pair.Attribs) == null);
        pair.PsRegs[input] = different;
        Equal(false, ShaderDecompiler.Translate(pair).Vs == expected.Vs);
    }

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
        Equal(true, GfdVariants.PixelSource(active, pair.PsCode));
        Equal(false, GfdVariants.PixelSource(active[..^missingByte], pair.PsCode));
        uint[]? Find() => GfdVariants.Nearest([.. active, .. block], origin, pair);
        Equal(true, Find() == null);
        MemoryMarshal.Write(block.AsSpan(code), alternate);
        Equal(false, GfdVariants.PixelSource(block.AsSpan(body), pair.PsCode));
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
