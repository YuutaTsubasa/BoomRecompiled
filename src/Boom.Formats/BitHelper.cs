internal static class BitHelper
{
    private const int FLAG_BIT = 0x80;
    private const int BYTE_BITS = 8;
    private const int NIBBLE_BITS = 4;
    private const int NIBBLE_MASK = 0xF;
    private const int LOW_24_MASK = 0xFFFFFF;
    private const int HIGH_BYTE_SHIFT = 24;
    private const long UNIT = 1L;

    internal static bool HasFlag(uint value, uint flag) => (value & flag) != 0;
    internal static uint Without(uint value, uint mask) => value & ~mask;
    internal static int Low24(uint value) => (int)(value & LOW_24_MASK);
    internal static int HighByte(uint value) => (int)(value >> HIGH_BYTE_SHIFT);
    internal static long BlockSize(int exponent) => UNIT << exponent;
    internal static bool IsReference(byte flags, int bit) => (flags & (FLAG_BIT >> bit)) != 0;
    internal static int LengthField(byte high) => high >> NIBBLE_BITS;
    internal static int DistanceField(byte high, byte low) => ((high & NIBBLE_MASK) << BYTE_BITS) | low;

    internal static bool IsFunction(byte info)
    {
        const int functionType = 2;
        return (info & NIBBLE_MASK) == functionType;
    }

    internal static int SymbolIndex(uint info) => (int)(info >> BYTE_BITS);

    internal static ushort HighHalf(uint value)
    {
        const int halfBits = 16;
        return (ushort)(value >> halfBits);
    }

    internal static ushort AdjustedHighHalf(uint value)
    {
        const uint lowSignBit = 0x8000;
        return HighHalf(value + lowSignBit);
    }

    internal static uint Replace(uint value, uint field, uint mask) => (value & ~mask) | (field & mask);
}
