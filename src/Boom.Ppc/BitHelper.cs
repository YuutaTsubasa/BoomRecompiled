internal static class BitHelper
{
    private const int OP_SHIFT = 26;
    private const int DEST_SHIFT = 21;
    private const int A_SHIFT = 16;
    private const int B_SHIFT = 11;
    private const int C_SHIFT = 6;
    private const int XO_SHIFT = 1;
    private const int SPR_HALF_WIDTH = 5;
    private const int HALF_WORD = 16;
    private const int CR_FIELD_SHIFT = 2;
    private const int CR_FIELD_WIDTH = 4;
    private const int CR_FIELD_COUNT = 8;
    private const int CR_MASK_SHIFT = 12;
    private const int FPSCR_MASK_SHIFT = 17;
    private const int QUANTIZATION_SHIFT = 12;
    private const int INDEXED_QUANTIZATION_SHIFT = 7;
    private const int SIGN_EXTENSION_SHIFT = 4;
    private const int BRANCH_SIGN_SHIFT = 6;
    private const int LAST_BIT = 31;
    private const int REGISTER_MASK = 31;
    private const uint XO_10_MASK = 0x3FF;
    private const uint XO_9_MASK = 0x1FF;
    private const uint XO_6_MASK = 0x3F;
    private const uint XO_5_MASK = 0x1F;
    private const uint CR_FIELD_MASK = 0xF;
    private const uint CR_SELECT_MASK = 0xFF;
    private const uint CR_FIRST_BIT = 0x80000000u;
    private const uint CR_FIRST_FIELD = 0xF0000000u;
    private const uint FIRST_SELECTOR = 0x80;
    private const uint QUANTIZATION_MASK = 7;
    private const uint DISPLACEMENT_MASK = 0xFFF;
    private const uint IMMEDIATE_MASK = 0xFFFF;
    private const int BRANCH_ALIGNMENT_MASK = 3;
    private const uint BRANCH_DISPLACEMENT_MASK = 0xFFFC;
    private const uint LINK_FLAG = 1;
    private const uint ABSOLUTE_FLAG = 2;
    private const uint RECORD_FLAG = 1;
    private const uint OVERFLOW_FLAG = 0x400;
    private const uint SINGLE_FLAG = 0x8000;
    private const uint INDEXED_SINGLE_FLAG = 0x400;
    private const int IGNORE_CTR = 4;
    private const int CTR_ZERO = 2;
    private const int IGNORE_CR = 16;
    private const int CR_SET = 8;
    private const uint EMPTY_MASK = 0;

    public static int InsertionIndex(int searchResult) => ~searchResult;
    public static int Opcode(uint word) => (int)(word >> OP_SHIFT);
    public static int D(uint word) => (int)(word >> DEST_SHIFT) & REGISTER_MASK;
    public static int A(uint word) => (int)(word >> A_SHIFT) & REGISTER_MASK;
    public static int B(uint word) => (int)(word >> B_SHIFT) & REGISTER_MASK;
    public static int C(uint word) => (int)(word >> C_SHIFT) & REGISTER_MASK;
    public static int Xo10(uint word) => (int)((word >> XO_SHIFT) & XO_10_MASK);
    public static int Xo9(uint word) => (int)((word >> XO_SHIFT) & XO_9_MASK);
    public static int Xo6(uint word) => (int)((word >> XO_SHIFT) & XO_6_MASK);
    public static int Xo5(uint word) => (int)((word >> XO_SHIFT) & XO_5_MASK);
    public static bool Record(uint word) => (word & RECORD_FLAG) != 0;
    public static bool Overflow(uint word) => (word & OVERFLOW_FLAG) != 0;
    public static uint Immediate(uint word) => word & IMMEDIATE_MASK;
    public static uint HighHalf(uint value) => value << HALF_WORD;
    public static int Spr(uint word) => A(word) | B(word) << SPR_HALF_WIDTH;
    public static int CrField(int index) => index >> CR_FIELD_SHIFT;
    public static uint CrBit(int bit) => CR_FIRST_BIT >> bit;
    public static uint FpscrFields(uint word) => (word >> FPSCR_MASK_SHIFT) & CR_SELECT_MASK;
    public static uint FpscrImmediate(uint word) => (word >> CR_MASK_SHIFT) & CR_FIELD_MASK;
    public static uint Invert(uint mask) => ~mask;
    public static bool Link(uint word) => (word & LINK_FLAG) != 0;
    public static bool Absolute(uint word) => (word & ABSOLUTE_FLAG) != 0;
    public static int BranchOffset(uint word) =>
        (int)(word << BRANCH_SIGN_SHIFT) >> BRANCH_SIGN_SHIFT & ~BRANCH_ALIGNMENT_MASK;
    public static short ConditionalOffset(uint word) => (short)(word & BRANCH_DISPLACEMENT_MASK);
    public static bool TestCounter(int bo) => (bo & IGNORE_CTR) == 0;
    public static bool CounterZero(int bo) => (bo & CTR_ZERO) != 0;
    public static bool TestCondition(int bo) => (bo & IGNORE_CR) == 0;
    public static bool ConditionSet(int bo) => (bo & CR_SET) != 0;
    public static int PairedOffset(uint word) =>
        (short)((word & DISPLACEMENT_MASK) << SIGN_EXTENSION_SHIFT) >> SIGN_EXTENSION_SHIFT;
    public static bool Single(uint word) => (word & SINGLE_FLAG) != 0;
    public static bool IndexedSingle(uint word) => (word & INDEXED_SINGLE_FLAG) != 0;
    public static int Quantization(uint word) => (int)((word >> QUANTIZATION_SHIFT) & QUANTIZATION_MASK);
    public static int IndexedQuantization(uint word) =>
        (int)((word >> INDEXED_QUANTIZATION_SHIFT) & QUANTIZATION_MASK);

    public static uint RotateMask(int begin, int end)
    {
        var low = uint.MaxValue >> begin;
        var high = uint.MaxValue << (LAST_BIT - end);
        return begin <= end ? low & high : low | high;
    }

    public static uint ConditionMask(uint word)
    {
        var selectors = word >> CR_MASK_SHIFT;
        return Enumerable.Range(0, CR_FIELD_COUNT)
            .Where(i => _Selected(selectors, i))
            .Aggregate(EMPTY_MASK, _Include);
    }

    private static bool _Selected(uint selectors, int index) => (selectors & (FIRST_SELECTOR >> index)) != 0;
    private static uint _Include(uint mask, int index) => mask | CR_FIRST_FIELD >> (index * CR_FIELD_WIDTH);
}
