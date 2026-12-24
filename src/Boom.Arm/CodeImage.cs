using System.Buffers.Binary;

namespace Boom.Arm;

public sealed class CodeImage(byte[] bytes, uint baseAddress, uint textEnd)
{
    private const int MIN_READ_SIZE = 1;

    public byte[] Bytes { get; } = bytes;
    public uint Base { get; } = baseAddress;
    public uint TextEnd { get; } = textEnd;
    public uint End => Base + (uint)Bytes.Length;

    public bool Contains(uint address, int size = MIN_READ_SIZE) => address >= Base && address + (uint)size <= End;
    public bool InText(uint address) => address >= Base && address < TextEnd;

    public uint Read32(uint address) => BinaryPrimitives.ReadUInt32LittleEndian(Bytes.AsSpan((int)(address - Base)));
    public ushort Read16(uint address) => BinaryPrimitives.ReadUInt16LittleEndian(Bytes.AsSpan((int)(address - Base)));
    public byte Read8(uint address) => Bytes[address - Base];
}
