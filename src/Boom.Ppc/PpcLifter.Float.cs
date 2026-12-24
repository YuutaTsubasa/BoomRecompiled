using static System.String;

namespace Boom.Ppc;

public static partial class PpcLifter
{
    private static string _CrFp(Ctx x) => x.Rc ? RECORD_FLOAT : string.Empty;

    private static PpcLifted _SinglePrecision(Ctx x)
    {
        var d = x.D;
        var a = x.A;
        var b = x.B;
        var cc = x.C;
        string Set(string v) => Format(SET_SINGLE, _Single(v), _F(d), _P(d), _CrFp(x));
        return x.Xo5 switch
        {
            FDIV => x.Make(Set(Format(QUOTIENT, _F(a), _F(b)))),
            FSUB => x.Make(Set(Format(DIFFERENCE, _F(a), _F(b)))),
            FADD => x.Make(Set(Format(SUM, _F(a), _F(b)))),
            FSQRT => x.Make(Set(Format(SQRT, _F(b)))),
            FRES => x.Make(Set(Format(RECIPROCAL, _F(b)))),
            FMUL => x.Make(Set(Format(PRODUCT, _F(a), _F(cc)))),
            FMSUB => x.Make(Set(Format(FUSED_SUBTRACT, _F(a), _F(cc), _F(b)))),
            FMADD => x.Make(Set(Format(FUSED_ADD, _F(a), _F(cc), _F(b)))),
            FNMSUB => x.Make(Set(Format(NEGATED_FUSED_SUBTRACT, _F(a), _F(cc), _F(b)))),
            FNMADD => x.Make(Set(Format(NEGATED_FUSED_ADD, _F(a), _F(cc), _F(b)))),
            _ => throw _No($"op59 xo {x.Xo5}"),
        };
    }

    private static PpcLifted _DoublePrecision(Ctx x)
    {
        var d = x.D;
        var a = x.A;
        var b = x.B;
        var cc = x.C;
        string Set(string v) => Format(SET_DOUBLE, v, _F(d), _CrFp(x));
        switch (x.Xo5)
        {
            case FDIV: return x.Make(Set(Format(QUOTIENT, _F(a), _F(b))));
            case FSUB: return x.Make(Set(Format(DIFFERENCE, _F(a), _F(b))));
            case FADD: return x.Make(Set(Format(SUM, _F(a), _F(b))));
            case FSQRT: return x.Make(Set(Format(SQRT, _F(b))));
            case FSEL: return x.Make(Set(Format(SELECT_SIGN, _F(a), _F(cc), _F(b))));
            case FMUL: return x.Make(Set(Format(PRODUCT, _F(a), _F(cc))));
            case FRSQRTE: return x.Make(Set(Format(RECIPROCAL_SQRT, _F(b))));
            case FMSUB: return x.Make(Set(Format(FUSED_SUBTRACT, _F(a), _F(cc), _F(b))));
            case FMADD: return x.Make(Set(Format(FUSED_ADD, _F(a), _F(cc), _F(b))));
            case FNMSUB: return x.Make(Set(Format(NEGATED_FUSED_SUBTRACT, _F(a), _F(cc), _F(b))));
            case FNMADD: return x.Make(Set(Format(NEGATED_FUSED_ADD, _F(a), _F(cc), _F(b))));
        }

        switch (x.Xo10)
        {
            case FCMPU: case FCMPO: return x.Make(Format(COMPARE_FLOAT, BitHelper.CrField(d), _F(a), _F(b)));
            case FRSP: return x.Make(Format(SET_SINGLE, _Single(_F(b)), _F(d), _P(d), _CrFp(x)));
            case FCTIW: return x.Make(Set(Format(CONVERT_INTEGER, _F(b))));
            case FCTIWZ: return x.Make(Set(Format(TRUNCATE_INTEGER, _F(b))));
            case FNEG: return x.Make(Set(Format(NEGATE_FLOAT, _F(b))));
            case FMR: return x.Make(Set(_F(b)));
            case FNABS: return x.Make(Set(Format(NEGATIVE_ABSOLUTE, _F(b))));
            case FABS: return x.Make(Set(Format(ABSOLUTE, _F(b))));
            case MFFS: return x.Make(Set(READ_FPSCR));
            case MTFSF: return x.Make(Format(SET_FPSCR, BitHelper.FpscrFields(x.W), _F(b)));
            case MTFSFI: return x.Make(Format(SET_FPSCR_IMMEDIATE, BitHelper.CrField(d), BitHelper.FpscrImmediate(x.W)));
            case MTFSB1: return x.Make(Format(SET_FPSCR_BIT, _Hex(BitHelper.CrBit(d))));
            case MTFSB0: return x.Make(Format(CLEAR_FPSCR_BIT, _Hex(BitHelper.CrBit(d))));
            case MCRFS: return x.Make(Format(COPY_FPSCR_FIELD, BitHelper.CrField(d), TOP_FIELD_SHIFT - BitHelper.CrField(a) * FIELD_WIDTH));
            default: throw _No($"op63 xo {x.Xo10}");
        }
    }

    private static PpcLifted _PairedLoadStore(Ctx x)
    {
        var a = x.A;
        var disp = BitHelper.PairedOffset(x.W);
        var update = x.Op is PSQ_LU or PSQ_STU;
        if (update && a == 0) throw _No("psq update with rA=0");

        var ea = a == 0 ? _Hex((uint)disp) : Format(SUM, _R(a), _Hex((uint)disp));
        return _PairAccess(x, ea, update, x.Op is PSQ_L or PSQ_LU,
            BitHelper.Single(x.W), BitHelper.Quantization(x.W));
    }

    private static PpcLifted _PairAccess(Ctx x, string address, bool update, bool load, bool single, int quantization)
    {
        var writeBack = update ? Format(WRITE_BACK, _R(x.A)) : string.Empty;
        var lanes = single ? SINGLE_LANE : BOTH_LANES;
        return load
            ? x.Make(Format(LOAD_PAIR, address, lanes, quantization, writeBack, _F(x.D), _P(x.D)))
            : x.Make(Format(STORE_PAIR, address, lanes, quantization, _F(x.D), _P(x.D), writeBack));
    }

    private static PpcLifted _Paired(Ctx x)
    {
        var d = x.D;
        var a = x.A;
        var b = x.B;
        var cc = x.C;
        var xo6 = BitHelper.Xo6(x.W);
        if (xo6 is PSQ_LX or PSQ_STX or PSQ_LUX or PSQ_STUX)
        {
            var ea = Format(SUM, _Base(a), _R(b));
            return _PairAccess(x, ea, xo6 >= PSQ_LUX, xo6 is PSQ_LX or PSQ_LUX,
                BitHelper.IndexedSingle(x.W), BitHelper.IndexedQuantization(x.W));
        }

        string Pair(string v0, string v1) => Format(SET_PAIR, _Single(v0), _Single(v1), _F(d), _P(d), _CrFp(x));
        string PairRaw(string v0, string v1) => Format(SET_PAIR, v0, v1, _F(d), _P(d), _CrFp(x));
        PpcLifted Fused(string op) =>
            x.Make(Pair(Format(op, _F(a), _F(cc), _F(b)), Format(op, _P(a), _P(cc), _P(b))));
        string Fma(string m1, string m2, string add) => Format(FUSED_ADD, m1, m2, add);

        switch (x.Xo5)
        {
            case PS_SUM0: return x.Make(Pair(Format(SUM, _F(a), _P(b)), _P(cc)));
            case PS_SUM1: return x.Make(Pair(_F(cc), Format(SUM, _F(a), _P(b))));
            case PS_MULS0: return x.Make(Pair(Format(PRODUCT, _F(a), _F(cc)), Format(PRODUCT, _P(a), _F(cc))));
            case PS_MULS1: return x.Make(Pair(Format(PRODUCT, _F(a), _P(cc)), Format(PRODUCT, _P(a), _P(cc))));
            case PS_MADDS0: return x.Make(Pair(Fma(_F(a), _F(cc), _F(b)), Fma(_P(a), _F(cc), _P(b))));
            case PS_MADDS1: return x.Make(Pair(Fma(_F(a), _P(cc), _F(b)), Fma(_P(a), _P(cc), _P(b))));
            case PS_DIV: return x.Make(Pair(Format(QUOTIENT, _F(a), _F(b)), Format(QUOTIENT, _P(a), _P(b))));
            case PS_SUB: return x.Make(Pair(Format(DIFFERENCE, _F(a), _F(b)), Format(DIFFERENCE, _P(a), _P(b))));
            case PS_ADD: return x.Make(Pair(Format(SUM, _F(a), _F(b)), Format(SUM, _P(a), _P(b))));
            case PS_SEL: return x.Make(PairRaw(Format(SELECT_SIGN, _F(a), _F(cc), _F(b)), Format(SELECT_SIGN, _P(a), _P(cc), _P(b))));
            case PS_RES: return x.Make(Pair(Format(RECIPROCAL, _F(b)), Format(RECIPROCAL, _P(b))));
            case PS_MUL: return x.Make(Pair(Format(PRODUCT, _F(a), _F(cc)), Format(PRODUCT, _P(a), _P(cc))));
            case PS_RSQRTE: return x.Make(Pair(Format(RECIPROCAL_SQRT, _F(b)), Format(RECIPROCAL_SQRT, _P(b))));
            case PS_MSUB: return Fused(FUSED_SUBTRACT);
            case PS_MADD: return Fused(FUSED_ADD);
            case PS_NMSUB: return Fused(NEGATED_FUSED_SUBTRACT);
            case PS_NMADD: return Fused(NEGATED_FUSED_ADD);
        }

        switch (x.Xo10)
        {
            case PS_CMPU0: case PS_CMPO0: return x.Make(Format(COMPARE_FLOAT, BitHelper.CrField(d), _F(a), _F(b)));
            case PS_CMPU1: case PS_CMPO1: return x.Make(Format(COMPARE_FLOAT, BitHelper.CrField(d), _P(a), _P(b)));
            case PS_NEG: return x.Make(PairRaw(Format(NEGATE_FLOAT, _F(b)), Format(NEGATE_FLOAT, _P(b))));
            case PS_MR: return x.Make(PairRaw(_F(b), _P(b)));
            case PS_NABS: return x.Make(PairRaw(Format(NEGATIVE_ABSOLUTE, _F(b)), Format(NEGATIVE_ABSOLUTE, _P(b))));
            case PS_ABS: return x.Make(PairRaw(Format(ABSOLUTE, _F(b)), Format(ABSOLUTE, _P(b))));
            case PS_MERGE00: return x.Make(PairRaw(_F(a), _F(b)));
            case PS_MERGE01: return x.Make(PairRaw(_F(a), _P(b)));
            case PS_MERGE10: return x.Make(PairRaw(_P(a), _F(b)));
            case PS_MERGE11: return x.Make(PairRaw(_P(a), _P(b)));
            case DCBZ_L: return x.Make(Format(ZERO_CACHE_LINE, _Base(a), _R(b)));
            default: throw _No($"paired xo {x.Xo10}");
        }
    }
}
