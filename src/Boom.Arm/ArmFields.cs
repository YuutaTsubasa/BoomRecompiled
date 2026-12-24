using static BitHelper;

namespace Boom.Arm;

internal static class ArmFields
{
    public const int ARM_SIZE = 4;
    public const int THUMB_SIZE = 2;
    public const int ARM_PC_BIAS = 8;
    public const int THUMB_PC_BIAS = 4;
    public const int WORD_SIZE = 4;
    public const int HALF_SIZE = 2;
    public const int BYTE_SIZE = 1;
    public const int WORD_BITS = 32;
    public const int SIGN_BIT = 31;
    public const int REGISTER_COUNT = 16;
    public const int LOW_REGISTERS = 8;
    public const int SP = 13;
    public const int LR = 14;
    public const int PC = 15;
    public const int PC_MASK = 0x8000;
    public const int LR_MASK = 0x4000;
    public const int REGISTER_MASK = 15;
    public const int LOW_REGISTER_MASK = 7;
    public const int IMMEDIATE_MASK = 0xFF;
    public const int RD_SHIFT = 12;
    public const int RN_SHIFT = 16;
    public const int ROTATION_SHIFT = 8;
    public const int ROTATION_UNIT = 2;
    public const int CONDITION_SHIFT = 28;
    public const int EXTENDED_CONDITION = 15;
    public const int CLASS_SHIFT = 25;
    public const int CLASS_MASK = 7;
    public const int BRANCH_CLASS = 5;
    public const int MULTIPLE_CLASS = 4;
    public const int LINK_BIT = 24;
    public const int LOAD_BIT = 20;
    public const int SET_BIT = 1;
    public const int CLEAR_BIT = 0;
    public const uint WORD_ALIGNMENT = 3;
    public const uint NO_TARGET = 0;
    public const uint THUMB_TAG = 1;
    public const int LSL = 0;
    public const int LSR = 1;
    public const int ASR = 2;

    public static uint Untag(uint address) => Without(address, THUMB_TAG);
    public static uint Thumb(uint address) => Combine(address, THUMB_TAG);
    public static uint Successor(Lifted l) => l.Thumb ? Thumb(l.NextAddress) : l.NextAddress;

    public static uint RotatedImmediate(uint word) =>
        uint.RotateRight(Mask(word, IMMEDIATE_MASK), (int)Extract(word, ROTATION_SHIFT, REGISTER_MASK) * ROTATION_UNIT);

    public static IEnumerable<int> Registers(int list, int count) =>
        Enumerable.Range(0, count).Where(i => HasAny(list, SignedFlag(i)));

    public static IEnumerable<uint> Pending(Stack<uint> work)
    {
        const int firstEntry = 0;
        const int stride = 1;
        return Enumerable.InfiniteSequence(firstEntry, stride)
            .TakeWhile(_ => work.Count > 0)
            .Select(_ => work.Pop());
    }
}
