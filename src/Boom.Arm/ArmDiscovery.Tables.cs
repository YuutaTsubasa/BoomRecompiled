using static BitHelper;
using static Boom.Arm.ArmFields;

namespace Boom.Arm;

public sealed partial class ArmDiscovery
{
    private const int TABLE_LOOKBACK = 10;
    private const int MAX_RELATIVE_CASES = 512;
    private const uint ADD_REG_MASK = 0xFFF0FFF0;
    private const uint ADD_REG_PC = 0xE080F000;
    private const int SWITCH_PROLOGUE = 16;
    private const int ADD_DISTANCE = 6;
    private const int LOAD_DISTANCE = 4;
    private const int BOUND_LOOKBACK = 8;
    private const int MAX_THUMB_CASES = 1024;
    private const int NO_CASES = 0;
    private const int LOW_SOURCE_SHIFT = 3;
    private const int OFFSET_SHIFT = 6;
    private const int OFFSET_MASK = 31;
    private const int TEST_SHIFT = 8;
    private const int TEST_MASK = 15;
    private const int CARRY_SET = 2;
    private const int CARRY_CLEAR = 3;
    private const int HIGHER = 8;
    private const int LOWER_SAME = 9;
    private const int ADD_TARGET_MASK = 0xFFC7;
    private const int ADD_TARGET = 0x4487;
    private const int SCALE_INDEX = 0x0040;
    private const int SCALE_MASK = 0xFFC0;
    private const int LOAD_MASK = 0xF83F;
    private const int LOAD_HALF = 0x8800;
    private const int LOAD_BYTE = 0x7800;
    private const int ADD_BASE = 0x4478;
    private const int COMPARE_MASK = 0xF800;
    private const int COMPARE = 0x2800;
    private const int BRANCH_MASK = 0xF000;
    private const int CONDITIONAL_BRANCH = 0xD000;

    private IEnumerable<uint> _ArmRelativeTable(uint a)
    {
        var word = Image.Read32(a);
        if (Mask(word, ADD_REG_MASK) != ADD_REG_PC) return [];

        var rn = Extract(word, RN_SHIFT, REGISTER_MASK);
        var rm = Mask(word, REGISTER_MASK);
        uint? Address(uint p)
        {
            var instruction = Image.Read32(p);
            var rd = Extract(instruction, RD_SHIFT, REGISTER_MASK);
            return rd == rn || rd == rm ? _AdrValue(p, instruction) : null;
        }

        var tableBase = _Before(a, TABLE_LOOKBACK).Select(Address).FirstOrDefault(value => value.HasValue);
        if (tableBase is not { } b || HasAny(b, WORD_ALIGNMENT)) return [];

        return Enumerable.Range(0, MAX_RELATIVE_CASES).Select(i => b + (uint)i * WORD_SIZE)
            .TakeWhile(Image.InText).Select(at => b + Image.Read32(at))
            .TakeWhile(target => target != a && _LooksLikeArmCode(target));
    }

    private IEnumerable<uint> _ThumbSwitch(uint a)
    {
        if (!Image.InText(a - SWITCH_PROLOGUE)) return [];

        var h = (int)Image.Read16(a);
        if (Mask(h, ADD_TARGET_MASK) != ADD_TARGET) return [];

        var rt = Extract(h, LOW_SOURCE_SHIFT, LOW_REGISTER_MASK);
        var sameRegisters = Combine(ShiftLeft(rt, LOW_SOURCE_SHIFT), rt);
        if (Image.Read16(a - THUMB_SIZE) != Combine(SCALE_INDEX, sameRegisters)) return [];

        var load = (int)Image.Read16(a - LOAD_DISTANCE);
        var half = Mask(load, LOAD_MASK) == Combine(LOAD_HALF, sameRegisters);
        if (!half && Mask(load, LOAD_MASK) != Combine(LOAD_BYTE, sameRegisters)) return [];

        var addPc = a - ADD_DISTANCE;
        if (Image.Read16(addPc) != Combine(ADD_BASE, rt)) return [];

        var width = half ? HALF_SIZE : BYTE_SIZE;
        var tableBase = addPc + THUMB_PC_BIAS + (uint)(Extract(load, OFFSET_SHIFT, OFFSET_MASK) * width);
        var count = _CaseCount(addPc - THUMB_SIZE, rt, half);
        if (count <= 0 || count > MAX_THUMB_CASES) return [];

        uint Target(uint at) => a + THUMB_PC_BIAS + (uint)(half ? Image.Read16(at) : Image.Read8(at)) * THUMB_SIZE;
        return Enumerable.Range(0, count).Select(i => tableBase + (uint)(i * width))
            .TakeWhile(Image.InText).Select(Target).Where(Image.InText).Select(Thumb);
    }

    private int _CaseCount(uint back, int index, bool half)
    {
        if (half)
        {
            var shift = (int)Image.Read16(back);
            if (Mask(shift, SCALE_MASK) != SCALE_INDEX || Mask(shift, LOW_REGISTER_MASK) != index) return NO_CASES;

            index = Extract(shift, LOW_SOURCE_SHIFT, LOW_REGISTER_MASK);
            back -= THUMB_SIZE;
        }

        bool IsCompare(uint p)
        {
            var word = (int)Image.Read16(p);
            return Mask(word, COMPARE_MASK) == COMPARE && Extract(word, TEST_SHIFT, LOW_REGISTER_MASK) == index;
        }

        var compare = Enumerable.Sequence(NO_CASES, BOUND_LOOKBACK, THUMB_SIZE).Select(d => back - (uint)d)
            .Where(IsCompare).Cast<uint?>().FirstOrDefault();
        if (compare is not { } position) return NO_CASES;

        var br = (int)Image.Read16(position + THUMB_SIZE);
        if (Mask(br, BRANCH_MASK) != CONDITIONAL_BRANCH) return NO_CASES;

        var n = Mask((int)Image.Read16(position), IMMEDIATE_MASK);
        return Extract(br, TEST_SHIFT, TEST_MASK) switch
        {
            CARRY_SET or CARRY_CLEAR => n,
            HIGHER or LOWER_SAME => n + 1,
            _ => NO_CASES
        };
    }
}
