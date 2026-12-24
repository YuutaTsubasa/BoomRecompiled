using System.Buffers.Binary;

namespace FreeRiders.Core.IO;

internal static class BitHelper
{
    private const int SINGLE_BIT = 1;
    private const int BITS_PER_BYTE = 8;
    private const int MAX_BIT_COUNT = sizeof(uint) * BITS_PER_BYTE;
    private const int WINDOW_BYTE_COUNT = sizeof(ulong);
    private const int WINDOW_BIT_COUNT = WINDOW_BYTE_COUNT * BITS_PER_BYTE;
    private const uint CLEAR_BITS = 0;
    private const ulong MASK_UNIT = 1;

    public static uint ShiftLeft(uint value, int count) => (uint)((ulong)value << count);

    public static uint ShiftRight(uint value, int count) => (uint)((ulong)value >> count);

    public static uint Or(uint left, uint right) => left | right;

    public static bool GetBit(uint value, int bitOffset) =>
        GetBits(value, bitOffset, SINGLE_BIT) != CLEAR_BITS;

    public static bool HasAnyBits(uint value, uint mask) => (value & mask) != CLEAR_BITS;

    public static uint GetBits(uint value, int bitOffset, int bitCount)
    {
        _ValidateRange(bitOffset, bitCount, MAX_BIT_COUNT);
        return (uint)(((ulong)value >> bitOffset) & _CreateMask(bitCount));
    }

    public static uint GetBitsBigEndian(ReadOnlySpan<byte> data, int bitOffset, int bitCount)
    {
        _ValidateRange(bitOffset, bitCount, (long)data.Length * BITS_PER_BYTE);
        if (bitCount == CLEAR_BITS)
            return CLEAR_BITS;

        var byteOffset = bitOffset / BITS_PER_BYTE;
        var bitsToRead = bitOffset % BITS_PER_BYTE + bitCount;
        var bytesToRead = (bitsToRead + BITS_PER_BYTE - SINGLE_BIT) / BITS_PER_BYTE;
        var window = (Span<byte>)stackalloc byte[WINDOW_BYTE_COUNT];
        window.Clear();
        data.Slice(byteOffset, bytesToRead).CopyTo(window);
        var value = BinaryPrimitives.ReadUInt64BigEndian(window);
        var shift = WINDOW_BIT_COUNT - bitsToRead;
        return (uint)((value >> shift) & _CreateMask(bitCount));
    }

    private static ulong _CreateMask(int bitCount) => (MASK_UNIT << bitCount) - MASK_UNIT;

    private static void _ValidateRange(int bitOffset, int bitCount, long availableBits)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bitOffset);
        ArgumentOutOfRangeException.ThrowIfNegative(bitCount);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(bitCount, MAX_BIT_COUNT);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((long)bitOffset + bitCount, availableBits, nameof(bitOffset));
    }
}
