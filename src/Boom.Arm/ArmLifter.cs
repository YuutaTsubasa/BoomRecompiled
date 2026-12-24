using static BitHelper;
using static Boom.Arm.ArmFields;
using static Boom.Arm.Emit;
using static System.String;

namespace Boom.Arm;

public static partial class ArmLifter
{

    private sealed class UnsupportedException(string message) : Exception(message);

    private readonly record struct Ctx(CodeImage Image, uint Addr, uint Insn, int Cond, uint Pc)
    {
        public int Offset => (int)Extract(Insn, OFFSET_SHIFT, OFFSET_MASK);
        public int Rotation => (int)Extract(Insn, ROTATION_SHIFT, ROTATION_MASK);
        public int Shift => (int)Extract(Insn, SHIFT_SHIFT, SHIFT_MASK);
        public int ShiftAmount => (int)Extract(Insn, SHIFT_AMOUNT_SHIFT, SHIFT_AMOUNT_MASK);
        public int Rs => (int)Extract(Insn, RS_SHIFT, RS_MASK);
        public int RegisterList => (int)Extract(Insn, REGISTER_LIST_SHIFT, REGISTER_LIST_MASK);
        public int Rd => (int)Extract(Insn, RD_SHIFT, RD_MASK);
        public int Rn => (int)Extract(Insn, RN_SHIFT, RN_MASK);
        public int Saturation => (int)Extract(Insn, SATURATION_SHIFT, SATURATION_MASK);
        public int SubOp => (int)Extract(Insn, SUB_OP_SHIFT, SUB_OP_MASK);
        public int HalfOp => (int)Extract(Insn, HALF_OP_SHIFT, HALF_OP_MASK);
        public int DataOp => (int)Extract(Insn, DATA_OP_SHIFT, DATA_OP_MASK);
        public int MediaOp => (int)Extract(Insn, MEDIA_OP_SHIFT, MEDIA_OP_MASK);
        public int Rm => (int)Extract(Insn, RM_SHIFT, RM_MASK);
        public int ShiftType => (int)Extract(Insn, SHIFT_TYPE_SHIFT, SHIFT_TYPE_MASK);
        public int Immediate => (int)Extract(Insn, IMMEDIATE_SHIFT, IMMEDIATE_MASK);
        public int MediaSubOp => (int)Extract(Insn, MEDIA_SUB_OP_SHIFT, MEDIA_SUB_OP_MASK);
        public int DualOp => (int)Extract(Insn, DUAL_OP_SHIFT, DUAL_OP_MASK);
        public bool Load => HasAny(Insn, LOAD_FLAG);
        public bool WriteBack => HasAny(Insn, WRITE_BACK_FLAG);
        public bool Byte => HasAny(Insn, BYTE_FLAG);
        public bool Add => HasAny(Insn, ADD_FLAG);
        public bool PreIndex => HasAny(Insn, PRE_INDEX_FLAG);
        public bool RegisterShift => HasAny(Insn, REGISTER_SHIFT_FLAG);
        public bool XHigh => HasAny(Insn, X_HIGH_FLAG);
        public bool YHigh => HasAny(Insn, Y_HIGH_FLAG);
        public bool NHigh => HasAny(Insn, N_HIGH_FLAG);

        public Lifted Make(string code, Flow flow = Flow.Next, uint target = 0, string? note = null) =>
            new(Addr, ARM_SIZE, false, Cond, code, flow, target, note);
        public Lifted Undefined(string why) =>
            new(Addr, ARM_SIZE, false, Cond, Format(UNDEFINED, Hex(Addr), Hex(Insn), why), Flow.Undefined, NO_TARGET, why);
        public string R(int n) => Read(n, Pc);
    }

    public static Lifted Lift(CodeImage image, uint addr)
    {
        var insn = image.Read32(addr);
        var cond = (int)ShiftRight(insn, CONDITION_SHIFT);
        var pc = addr + ARM_PC_BIAS;
        var ctx = new Ctx(image, addr, insn, cond == EXTENDED_CONDITION ? Lifted.ALWAYS : cond, pc);
        try
        {
            return cond == EXTENDED_CONDITION ? _Unconditional(ctx) : _Decode(ctx);
        }
        catch (UnsupportedException e)
        {
            return ctx.Undefined(e.Message);
        }
    }

    private static Exception _Unsupported(string what) => new UnsupportedException(what);

    private static Lifted _Unconditional(Ctx x)
    {
        var insn = x.Insn;
        if (Mask(insn, BLX_MASK) == BLX)
        {
            var offset = ShiftRight((int)ShiftLeft(insn, BRANCH_LEFT), BRANCH_RIGHT);
            var target = (uint)(x.Pc + offset + (x.PreIndex ? HALF_SIZE : CLEAR_BIT));
            return x.Make(Format(LINK, Hex(x.Addr + ARM_SIZE)), Flow.Call, Combine(target, THUMB_TAG));
        }

        if (Mask(insn, PLD_MASK) == PLD) return x.Make(PRELOAD);

        if (insn == CLREX) return x.Make(CLEAR_EXCLUSIVE);

        if (Mask(insn, SETEND_MASK) == SETEND) return x.Undefined(SET_ENDIAN);

        return x.Undefined(UNSUPPORTED_SPACE);
    }

    private static Lifted _RegisterData(Ctx x)
    {
        var insn = x.Insn;
        if (Mask(insn, MUL_MASK) == MUL) return _Multiply(x);

        if (Mask(insn, MULL_MASK) == MULL) return _MultiplyLong(x);

        if (Mask(insn, UMAAL_OP_MASK) == UMAAL_OP) return _Umaal(x);

        if (Mask(insn, SWP_MASK) == SWP) return _Swap(x);

        if (Mask(insn, EXCLUSIVE_MASK) == EXCLUSIVE) return _Exclusive(x);

        if (Mask(insn, EXTRA_TRANSFER_MASK) == EXTRA_TRANSFER && HasAny(insn, EXTRA_MODE)) return _ExtraLoadStore(x);

        if (Mask(insn, MISC_MASK) == MISC && Mask(insn, SPECIAL_MODE) != SPECIAL_MODE) return _Misc(x);

        return _DataProcessing(x, immediate: false);
    }

    private static Lifted _Decode(Ctx x)
    {
        var insn = x.Insn;
        switch (Extract(insn, CLASS_SHIFT, CLASS_MASK))
        {
            case DATA_REGISTER:
                return _RegisterData(x);
            case DATA_IMMEDIATE:
                if (Mask(insn, MSR_IMM_MASK) == MSR_IMM) return _MsrImmediate(x);

                if (Mask(insn, MOVW_MASK) == MOVW) throw _Unsupported("movw/movt (not ARMv6)");

                return _DataProcessing(x, immediate: true);
            case LOAD_IMMEDIATE:
                return _LoadStore(x, register: false);
            case LOAD_REGISTER:
                return HasAny(insn, MEDIA_FLAG) ? _Media(x) : _LoadStore(x, register: true);
            case MULTIPLE_CLASS:
                return _LoadStoreMultiple(x);
            case BRANCH_CLASS:
            {
                var offset = ShiftRight((int)ShiftLeft(insn, BRANCH_LEFT), BRANCH_RIGHT);
                var target = (uint)(x.Pc + offset);
                return x.PreIndex
                    ? x.Make(Format(LINK, Hex(x.Addr + ARM_SIZE)), Flow.Call, target)
                    : x.Make(string.Empty, Flow.Jump, target);
            }
            case COPROCESSOR_TRANSFER:
                return _CoprocessorLoadStore(x);
            default:
                if (x.PreIndex) return x.Make(Format(SVC, Hex(Mask(insn, SVC_MASK))));

                return _Coprocessor(x);
        }
    }
}
