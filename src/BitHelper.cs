using System.IO.Pipes;

internal static partial class BitHelper
{
    internal static PipeOptions Combine(PipeOptions left, PipeOptions right) => left | right;

    private const int LOW_BIT = 1;

    internal static int Combine(int left, int right) => left | right;

    internal static long Combine(long left, long right) => left | right;

    internal static uint Combine(uint left, uint right) => left | right;

    internal static ulong Combine(ulong left, ulong right) => left | right;

    internal static int Extract(int value, int offset, int mask) => (value >> offset) & mask;

    internal static uint Extract(uint value, int offset, uint mask) => (value >> offset) & mask;

    internal static ulong Extract(ulong value, int offset, ulong mask) => (value >> offset) & mask;

    internal static uint Flag(int position) => (uint)LOW_BIT << position;

    internal static bool HasAny(int value, int mask) => (value & mask) != 0;

    internal static bool HasAny(uint value, uint mask) => (value & mask) != 0;

    internal static bool HasAny(ulong value, ulong mask) => (value & mask) != 0;

    internal static int Invert(int value) => ~value;

    internal static uint Invert(uint value) => ~value;

    internal static ulong Invert(ulong value) => ~value;

    internal static int Mask(int value, int mask) => value & mask;

    internal static long Mask(long value, long mask) => value & mask;

    internal static uint Mask(uint value, uint mask) => value & mask;

    internal static ulong Mask(ulong value, ulong mask) => value & mask;

    internal static void Set(ref byte value, byte mask) => value |= mask;

    internal static int ShiftLeft(int value, int count) => value << count;

    internal static long ShiftLeft(long value, int count) => value << count;

    internal static uint ShiftLeft(uint value, int count) => value << count;

    internal static ulong ShiftLeft(ulong value, int count) => value << count;

    internal static int ShiftRight(int value, int count) => value >> count;

    internal static long ShiftRight(long value, int count) => value >> count;

    internal static uint ShiftRight(uint value, int count) => value >> count;

    internal static ulong ShiftRight(ulong value, int count) => value >> count;

    internal static int SignedFlag(int position) => (int)LOW_BIT << position;

    internal static long SignedFlag64(int position) => (long)LOW_BIT << position;

    internal static int Without(int value, int mask) => value & ~mask;

    internal static uint Without(uint value, uint mask) => value & ~mask;

    internal static ulong Without(ulong value, ulong mask) => value & ~mask;

    internal static int Xor(int left, int right) => left ^ right;

    internal static uint Xor(uint left, uint right) => left ^ right;

    internal static ulong Xor(ulong left, ulong right) => left ^ right;
}
