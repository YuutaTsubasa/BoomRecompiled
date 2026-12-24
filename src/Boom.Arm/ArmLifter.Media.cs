using static BitHelper;
using static Boom.Arm.ArmFields;
using static Boom.Arm.Emit;
using static System.String;

namespace Boom.Arm;

public static partial class ArmLifter
{
    private static Lifted _Saturate(Ctx x)
    {
        var rd = x.Rd;
        var rm = x.Rm;
        var (value, _) = ShiftImm(x.YHigh ? ASR : LSL, x.ShiftAmount, SHIFT_SOURCE);
        if (x.YHigh && x.ShiftAmount == 0) value = SIGN_FILL;
        var signed = !x.Byte;
        var bits = x.Saturation + (signed ? SET_BIT : CLEAR_BIT);
        return x.Make(Format(SATURATE, x.R(rm), rd, signed ? SIGNED_SATURATE : UNSIGNED_SATURATE, value, bits));
    }

    private static Lifted _Extend(Ctx x)
    {
        var insn = x.Insn;
        var rd = x.Rd;
        var rn = x.Rn;
        var rm = x.Rm;
        if (Mask(insn, EXTEND_MASK) == EXTEND)
        {
            var rot = x.Rotation * BYTE_BITS;
            var src = rot == 0 ? x.R(rm) : Format(ROTATE, x.R(rm), rot);
            var add = rn == PC ? null : x.R(rn);
            string Plus(string e) => add is null ? e : Format(SUM, add, e);
            return x.SubOp switch
            {
                SXTB16 => x.Make(Format(EXTEND_SIGNED_PAIR, rd, src, (add ?? ZERO_OPERAND))),
                SXTB => x.Make(Format(ASSIGN, rd, Plus(Format(SIGN_BYTE, src)))),
                SXTH => x.Make(Format(ASSIGN, rd, Plus(Format(SIGN_HALF, src)))),
                UXTB16 => x.Make(Format(EXTEND_UNSIGNED_PAIR, rd, src, (add ?? ZERO_OPERAND))),
                UXTB => x.Make(Format(ASSIGN, rd, Plus(Format(MASK_BYTE, src)))),
                UXTH => x.Make(Format(ASSIGN, rd, Plus(Format(MASK_HALF, src)))),
                _ => throw _Unsupported(BAD_EXTEND),
            };
        }

        return x.Undefined(BAD_PACK);
    }

    private const string BAD_PACK = "media 01101";
    private const string BAD_DUAL = "media 01110";

    private static Lifted _Pack(Ctx x)
    {
        var insn = x.Insn;
        var rd = x.Rd;
        var rn = x.Rn;
        var rm = x.Rm;
        if (Mask(insn, PKH_MASK) == PKH)
        {
            var shift = x.ShiftAmount;
            return x.YHigh
                ? x.Make(Format(PACK_TOP, rd, x.R(rn), x.R(rm), (shift == 0 ? SIGN_BIT : shift)))
                : x.Make(Format(PACK_BOTTOM, rd, x.R(rn), x.R(rm), shift));
        }

        if (Mask(insn, SSAT16_MASK) == SSAT16) return x.Make(Format(SAT_SIGNED_HALF, rd, x.R(rm), x.Rn + 1));

        if (Mask(insn, USAT16_MASK) == USAT16) return x.Make(Format(SAT_UNSIGNED_HALF, rd, x.R(rm), x.Rn));

        if (Mask(insn, SSAT_MASK) == SSAT || Mask(insn, USAT_MASK) == USAT) return _Saturate(x);

        if (Mask(insn, SEL_MASK) == SEL) return x.Make(Format(SELECT, rd, x.R(rn), x.R(rm)));

        if (Mask(insn, REV_MASK) == REV) return x.Make(Format(REVERSE_WORD, rd, x.R(rm)));

        if (Mask(insn, REV16_MASK) == REV16) return x.Make(Format(REVERSE_HALF, x.R(rm), rd));

        if (Mask(insn, REVSH_MASK) == REVSH) return x.Make(Format(REVERSE_SIGNED_HALF, x.R(rm), rd));

        return _Extend(x);
    }

    private static Lifted _Dual(Ctx x)
    {
        var rm = x.Rm;
        var dRd = x.Rn;
        var ra = x.Rd;
        var rs = x.R(x.Rs);
        const int subtract = 1;
        var swap = x.XHigh ? TRUE : FALSE;
        var sub = x.DualOp == subtract ? TRUE : FALSE;
        var op1 = x.SubOp;
        var mm = x.R(rm);
        if (op1 == 0)
        {
            var acc = ra == PC ? ZERO_OPERAND : x.R(ra);
            return x.Make(Format(DUAL_PRODUCT, dRd, mm, rs, swap, sub, acc));
        }

        if (op1 == DUAL_LONG)
        {
            return x.Make(Format(DUAL_ACCUMULATE, dRd, ra, mm, rs, swap, sub, ra, dRd));
        }

        return op1 == HIGH_PRODUCT ? _HighProduct(x, mm, rs) : x.Undefined(BAD_DUAL);
    }

    private static Lifted _HighProduct(Ctx x, string mm, string rs)
    {
        var op2 = x.DualOp;
        var ra = x.Rd;
        var dRd = x.Rn;
        var round = x.XHigh ? ROUND : string.Empty;
        var product = Format(PRODUCT, mm, rs);
        if (op2 == 0)
        {
            var acc = ra == PC ? EMPTY_ACCUMULATOR : Format(HIGH_ACCUMULATOR, x.R(ra));
            return x.Make(Format(PRODUCT_HIGH, dRd, acc, product, round));
        }

        if (op2 == HIGH_SUBTRACT)
            return x.Make(Format(DIFFERENCE_HIGH, dRd, x.R(ra), product, round));

        return x.Undefined(BAD_DUAL);
    }

    private static Lifted _Media(Ctx x)
    {
        var insn = x.Insn;
        var rn = x.Rn;
        var rd = x.Rd;
        var rm = x.Rm;
        switch (x.MediaOp)
        {
            case MEDIA_PARALLEL:
            {
                var prefix = x.SubOp switch
                {
                    S_PREFIX => SIGNED,
                    Q_PREFIX => SATURATED,
                    SH_PREFIX => HALVED,
                    U_PREFIX => UNSIGNED,
                    UQ_PREFIX => UNSIGNED_SATURATED,
                    UH_PREFIX => UNSIGNED_HALVED,
                    _ => throw _Unsupported(BAD_PREFIX)
                };
                var opName = x.MediaSubOp switch
                {
                    ADD16 => ADD_HALF,
                    ASX => ADD_SUB,
                    SAX => SUB_ADD,
                    SUB16 => SUB_HALF,
                    ADD8 => ADD_BYTE,
                    SUB8 => SUB_BYTE,
                    _ => throw _Unsupported(BAD_PARALLEL)
                };
                return x.Make(Format(PARALLEL, rd, prefix, opName, x.R(rn), x.R(rm)));
            }
            case MEDIA_PACK: return _Pack(x);
            case MEDIA_MULTIPLY: return _Dual(x);
            default:
                if (Mask(insn, USAD8_MASK) == USAD8)
                {
                    var dRd = x.Rn;
                    var ra = x.Rd;
                    var acc = ra == PC ? string.Empty : Format(ACCUMULATE, x.R(ra));
                    return x.Make(Format(SUM_ABSOLUTE, dRd, x.R(rm), x.R(x.Rs), acc));
                }

                throw _Unsupported("media 01111");
        }
    }
}
