internal static class BitHelper
{
    private const uint THUMB = 1, ARM_ALIGNMENT_MASK = 3;
    private const int CONDITION_POSITION = 28;
    private const uint ALWAYS = 0xE, ELF_EXECUTABLE = 4;
    private const int SYMBOL_TYPE_MASK = 0xF, FUNCTION = 2;

    internal static bool Thumb(uint address) => (address & THUMB) != 0;
    internal static uint Instruction(uint address) => address & ~THUMB;
    internal static bool Aligned(uint address) => (address & ARM_ALIGNMENT_MASK) == 0;
    internal static bool Unconditional(uint instruction) => instruction >> CONDITION_POSITION == ALWAYS;
    internal static bool Executable(uint flags) => (flags & ELF_EXECUTABLE) != 0;
    internal static bool Function(byte info) => (info & SYMBOL_TYPE_MASK) == FUNCTION;
}
