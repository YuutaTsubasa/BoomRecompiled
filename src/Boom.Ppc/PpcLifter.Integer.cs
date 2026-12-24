using static System.String;

namespace Boom.Ppc;

public static partial class PpcLifter
{
    private static PpcLifted _Integer(Ctx x)
    {
        var d = x.D;
        var a = x.A;
        var b = x.B;
        string Assign(int register, string expr) => x.Rc
            ? Format(ASSIGN_AND_RECORD, expr, _R(register), _Cr0(RESULT))
            : Format(ASSIGN, _R(register), expr);
        string Arith(string expr) => Assign(d, expr);
        string Logic(string expr) => Assign(a, expr);

        switch (x.Xo9)
        {
            case ADD: return _Oe(x) ?? x.Make(Arith(Format(SUM, _R(a), _R(b))));
            case SUBF: return _Oe(x) ?? x.Make(Arith(Format(DIFFERENCE, _R(b), _R(a))));
            case ADDC: return _Oe(x) ?? x.Make(Arith(Format(ADD_CARRY, _R(a), _R(b))));
            case SUBFC: return _Oe(x) ?? x.Make(Arith(Format(SUBTRACT_CARRY, _R(a), _R(b))));
            case ADDE: return _Oe(x) ?? x.Make(Arith(Format(ADD_EXTENDED, _R(a), _R(b))));
            case SUBFE: return _Oe(x) ?? x.Make(Arith(Format(SUBTRACT_EXTENDED, _R(a), _R(b))));
            case ADDZE: return _Oe(x) ?? x.Make(Arith(Format(ADD_ZERO, _R(a))));
            case SUBFZE: return _Oe(x) ?? x.Make(Arith(Format(SUBTRACT_ZERO, _R(a))));
            case ADDME: return _Oe(x) ?? x.Make(Arith(Format(ADD_MINUS_ONE, _R(a))));
            case SUBFME: return _Oe(x) ?? x.Make(Arith(Format(SUBTRACT_MINUS_ONE, _R(a))));
            case NEG: return _Oe(x) ?? x.Make(Arith(Format(NEGATE_WORD, _R(a))));
            case MULLW: return _Oe(x) ?? x.Make(Arith(Format(PRODUCT_LOW, _R(a), _R(b))));
            case MULHW: return x.Make(Arith(Format(PRODUCT_HIGH, _R(a), _R(b))));
            case MULHWU: return x.Make(Arith(Format(UNSIGNED_PRODUCT_HIGH, _R(a), _R(b))));
            case DIVW: return _Oe(x) ?? x.Make(Arith(Format(DIVIDE_SIGNED, _R(a), _R(b))));
            case DIVWU: return _Oe(x) ?? x.Make(Arith(Format(DIVIDE_UNSIGNED, _R(b), _R(a))));
        }

        switch (x.Xo10)
        {
            case CMP: return x.Make(Format(COMPARE_SIGNED, BitHelper.CrField(d), _R(a), _R(b)));
            case CMPL: return x.Make(Format(COMPARE_UNSIGNED, BitHelper.CrField(d), _R(a), _R(b)));
            case TW: return x.Make(Format(TRAP_REGISTER, d, _R(a), _R(b), _Hex(x.Addr)));
            case AND: return x.Make(Logic(Format(BIT_AND, _R(d), _R(b))));
            case ANDC: return x.Make(Logic(Format(BIT_AND_NOT, _R(d), _R(b))));
            case OR: return x.Make(Logic(d == b ? _R(d) : Format(BIT_OR, _R(d), _R(b))));
            case ORC: return x.Make(Logic(Format(BIT_OR_NOT, _R(d), _R(b))));
            case XOR: return x.Make(Logic(Format(BIT_XOR, _R(d), _R(b))));
            case NOR: return x.Make(Logic(Format(BIT_NOR, _R(d), _R(b))));
            case NAND: return x.Make(Logic(Format(BIT_NAND, _R(d), _R(b))));
            case EQV: return x.Make(Logic(Format(BIT_EQUIVALENT, _R(d), _R(b))));
            case CNTLZW: return x.Make(Logic(Format(LEADING_ZEROS, _R(d))));
            case EXTSH: return x.Make(Logic(Format(EXTEND_HALF, _R(d))));
            case EXTSB: return x.Make(Logic(Format(EXTEND_BYTE, _R(d))));
            case SLW: return x.Make(Logic(Format(SHIFT_LEFT, _R(b), _R(d))));
            case SRW: return x.Make(Logic(Format(SHIFT_RIGHT, _R(b), _R(d))));
            case SRAW: return x.Make(Logic(Format(ARITHMETIC_SHIFT, _R(d), _R(b))));
            case SRAWI: return x.Make(Logic(Format(ARITHMETIC_IMMEDIATE, _R(d), b)));

            case MFCR: return x.Make(Format(READ_CR, _R(d)));
            case MTCRF:
            {
                var mask = BitHelper.ConditionMask(x.W);
                return x.Make(Format(UPDATE_CR, _Hex(BitHelper.Invert(mask)), _R(d), _Hex(mask)));
            }

            case MCRXR: return x.Make(Format(MOVE_XER, BitHelper.CrField(d)));
            case MFSPR: return _MoveSpr(x, toGpr: true);
            case MTSPR: return _MoveSpr(x, toGpr: false);
            case MFTB:
            {
                var spr = BitHelper.Spr(x.W);
                return x.Make(Format(spr == TIME_BASE_UPPER ? READ_TIME_HIGH : READ_TIME_LOW, _R(d)));
            }

            case MFMSR: return x.Make(Format(READ_MSR, _R(d)));
            case MTMSR: return x.Make(Format(WRITE_MSR, _R(d)));

            case SYNC: case EIEIO: case DCBF: case DCBST: case DCBT: case DCBTST: case DCBI: case ICBI:
                return x.Make(CACHE_SYNC);
            case DCBZ: return x.Make(Format(ZERO_CACHE_LINE, _Base(a), _R(b)));

            case LWARX: return x.Make(Format(LOAD_RESERVED, _R(d), _Base(a), _R(b)));
            case STWCX: return x.Make(Format(STORE_CONDITIONAL, _Base(a), _R(b), _R(d)));
        }

        return _IndexedLoadStore(x);
    }

    private static PpcLifted? _Oe(Ctx x) => x.Oe ? x.Undefined(UNSUPPORTED_OVERFLOW) : null;

    private static PpcLifted _MoveSpr(Ctx x, bool toGpr)
    {
        var spr = BitHelper.Spr(x.W);
        var rd = _R(x.D);
        string? reg = spr switch
        {
            XER => null,
            LR => LINK_REGISTER,
            CTR => COUNT_REGISTER,
            >= GQR_ALIAS_START and <= GQR_ALIAS_END => Format(QUANTIZATION_REGISTER, spr - GQR_ALIAS_START),
            >= GQR_START and <= GQR_END => Format(QUANTIZATION_REGISTER, spr - GQR_START),
            _ => throw _No($"spr {spr}"),
        };
        if (spr == XER) return toGpr ? x.Make(Format(READ_XER, rd)) : x.Make(Format(WRITE_XER, rd));

        return toGpr ? x.Make(Format(ASSIGN, rd, reg)) : x.Make(Format(ASSIGN, reg, rd));
    }
}
