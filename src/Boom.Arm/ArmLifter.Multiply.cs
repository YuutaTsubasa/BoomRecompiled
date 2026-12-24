using static Boom.Arm.ArmFields;
using static Boom.Arm.Emit;
using static System.String;

namespace Boom.Arm;

public static partial class ArmLifter
{
    private static Lifted _Multiply(Ctx x)
    {
        var rd = x.Rn;
        var rn = x.Rd;
        var rs = x.Rs;
        var rm = x.Rm;
        var acc = x.WriteBack ? Format(ACCUMULATE, x.R(rn)) : string.Empty;
        var code = Format(MULTIPLY, x.R(rm), x.R(rs), acc, Reg(rd), (x.Load ? SetNZ(RESULT) : string.Empty));
        return x.Make(code);
    }

    private static Lifted _MultiplyLong(Ctx x)
    {
        var hi = x.Rn;
        var lo = x.Rd;
        var rs = x.R(x.Rs);
        var rm = x.R(x.Rm);
        var signed = x.Byte;
        var product = signed ? Format(SIGNED_PRODUCT, rm, rs) : Format(UNSIGNED_PRODUCT, rm, rs);
        var acc = x.WriteBack ? Format(LONG_ACCUMULATE, hi, lo) : string.Empty;
        var flags = x.Load ? LONG_FLAGS : string.Empty;
        return x.Make(Format(LONG_MULTIPLY, product, acc, lo, hi, flags));
    }

    private static Lifted _Umaal(Ctx x)
    {
        var hi = x.Rn;
        var lo = x.Rd;
        return x.Make(Format(UMAAL, x.R(x.Rm), x.R(x.Rs), lo, hi, lo, hi));
    }

    private static Lifted _HalfwordMultiply(Ctx x)
    {
        var rd = x.Rn;
        var rn = x.Rd;
        var rs = x.R(x.Rs);
        var rm = x.R(x.Rm);
        var xTop = x.XHigh;
        var yTop = x.YHigh;
        string Half(string r, bool top) => top ? Format(TOP_HALF, r) : Format(LOWER_HALF, r);
        switch (x.HalfOp)
        {
            case SMLA:
                return x.Make(Format(HALF_MAC, rd, Half(rm, xTop), Half(rs, yTop), x.R(rn)));
            case SMULW:
            {
                var w = Format(WORD_HALF_MULTIPLY, rm, Half(rs, yTop));
                return xTop
                    ? x.Make(Format(ASSIGN, rd, w))
                    : x.Make(Format(HALF_ACCUMULATE, rd, w, x.R(rn)));
            }
            case SMLAL:
                return x.Make(Format(HALF_LONG, rd, rn, Half(rm, xTop), Half(rs, yTop), rn, rd));
            default:
                return x.Make(Format(HALF_MULTIPLY, rd, Half(rm, xTop), Half(rs, yTop)));
        }
    }

    private static Lifted? _Literal(Ctx x)
    {
        if (x.Rn != PC || !x.PreIndex || x.WriteBack || !x.Load || x.Byte) return null;

        var literal = x.Add ? x.Pc + (uint)x.Offset : x.Pc - (uint)x.Offset;
        if (!x.Image.InText(literal) || !x.Image.Contains(literal, WORD_SIZE)) return null;

        var value = Hex(x.Image.Read32(literal));
        if (x.Rd == PC) return x.Make(Format(NEXT_ADDRESS, value), Flow.IndirectJump, NO_TARGET, LITERAL_PC);

        return x.Make(Format(LITERAL, Reg(x.Rd), value, literal), Flow.Next, NO_TARGET, Format(LITERAL_NOTE, literal));
    }
}
