using static BitHelper;
using static Boom.Arm.ArmFields;
using static Boom.Arm.Emit;
using static System.String;
using System.Text;

namespace Boom.Arm;

public static partial class ArmLifter
{
    private static Lifted _VfpPair(Ctx x, bool dbl)
    {
        var load = x.Load;
        var rt = x.Rd;
        var rt2 = x.Rn;
        if (dbl)
        {
            var d = Combine(x.Rm, x.XHigh ? DOUBLE_COUNT : CLEAR_BIT);
            return load
                ? x.Make(Format(READ_D_PAIR, d, rt, rt2))
                : x.Make(Format(WRITE_D_PAIR, d, x.R(rt2), x.R(rt)));
        }

        var s = _SingleIndex(x.Rm, x.XHigh);
        return load
            ? x.Make(Format(READ_S_PAIR, rt, s, rt2, s + 1))
            : x.Make(Format(WRITE_S_PAIR, s, x.R(rt), s + 1, x.R(rt2)));
    }

    private static Lifted _VfpAccess(Ctx x, bool dbl, int vd, uint imm)
    {
        var rn = x.Rn;
        var u = x.Add;
        var load = x.Load;
        var baseExpr = rn == PC ? Hex(Without(x.Pc, WORD_ALIGNMENT)) : Format(REGISTER, rn);
        var a = Format(VFP_ADDRESS, baseExpr, (u ? PLUS : MINUS), Hex(imm));
        if (dbl)
            return load ? x.Make(Format(LOAD_D, vd, a)) : x.Make(Format(STORE_D, a, vd));

        return load ? x.Make(Format(LOAD_S, vd, a)) : x.Make(Format(STORE_S, a, vd));
    }

    private static Lifted _CoprocessorLoadStore(Ctx x)
    {
        var insn = x.Insn;
        var cp = x.Rs;
        if (cp != VFP_SINGLE && cp != VFP_DOUBLE) throw _Unsupported($"ldc/stc p{cp}");

        var dbl = cp == VFP_DOUBLE;

        if (Mask(insn, VMOV_PAIR_MASK) == VMOV_PAIR) return _VfpPair(x, dbl);

        var p = x.PreIndex;
        var u = x.Add;
        var w = x.WriteBack;
        var imm = (uint)x.Immediate * WORD_SIZE;
        var vd = dbl ? Combine(x.Rd, x.Byte ? DOUBLE_COUNT : CLEAR_BIT) : _SingleIndex(x.Rd, x.Byte);

        if (p && !w) return _VfpAccess(x, dbl, vd, imm);

        if (p == u) throw _Unsupported("vldm/vstm addressing");

        return _VfpBlock(x, dbl, vd, imm);
    }

    private static Lifted _VfpBlock(Ctx x, bool dbl, int vd, uint imm)
    {
        var rn = x.Rn;
        var load = x.Load;
        var u = x.Add;
        var w = x.WriteBack;
        var words = x.Immediate;
        var count = dbl ? words / HALF_SIZE : words;
        if (count == 0 || vd + count > (dbl ? DOUBLE_COUNT : SINGLE_COUNT)) throw _Unsupported("vldm/vstm register range");

        var sb = new StringBuilder(Format(MULTIPLE_ADDRESS, rn, (u ? BASE : Format(BASE_MINUS, Hex(imm)))));
        var template = (dbl, load) switch
        {
            (true, true) => LOAD_NEXT_D,
            (true, false) => STORE_NEXT_D,
            (false, true) => LOAD_NEXT_S,
            _ => STORE_NEXT_S
        };
        Enumerable.Range(vd, count).Aggregate(sb, (builder, i) => builder.AppendFormat(template, i));

        if (w) sb.Append(Format(FINAL_ADDRESS, rn, (u ? Format(BASE_PLUS, Hex(imm)) : Format(BASE_MINUS, Hex(imm)))));
        sb.Append(CLOSE_BLOCK);
        return x.Make(sb.ToString());
    }

    private const string BAD_TRANSFER = "vfp register transfer";

    private static Lifted _VfpTransfer(Ctx x, bool dbl, int rt)
    {
        var insn = x.Insn;
        if (Mask(insn, VMRS_MASK) == VMRS)
        {
            return rt == PC
                ? x.Make(COPY_FLAGS)
                : x.Make(Format(READ_FPSCR, rt));
        }

        if (Mask(insn, VMSR_MASK) == VMSR) return x.Make(Format(WRITE_FPSCR, x.R(rt)));

        if (Mask(insn, VMRS_SYSTEM_MASK) == VMRS_SYSTEM) return x.Make(Format(READ_SYSTEM, rt, x.Rn));

        if (Mask(insn, VMSR_SYSTEM_MASK) == VMSR_SYSTEM) return x.Make(Format(WRITE_SYSTEM, x.Rn, x.R(rt)));

        return _VfpLane(x, dbl, rt);
    }

    private static Lifted _VfpLane(Ctx x, bool dbl, int rt)
    {
        var insn = x.Insn;
        if (!dbl && Mask(insn, VMOV_SINGLE_MASK) == VMOV_SINGLE)
        {
            var s = _SingleIndex(x.Rn, x.NHigh);
            return x.Load ? x.Make(Format(READ_S, rt, s)) : x.Make(Format(WRITE_S, s, x.R(rt)));
        }

        if (dbl && Mask(insn, VMOV_DOUBLE_MASK) == VMOV_DOUBLE)
        {
            var d = Combine(x.Rn, x.NHigh ? DOUBLE_COUNT : CLEAR_BIT);
            var half = (d * HALF_SIZE) + (x.WriteBack ? SET_BIT : CLEAR_BIT);
            if (d >= DOUBLE_COUNT) throw _Unsupported("d16+");

            return x.Load ? x.Make(Format(READ_S, rt, half)) : x.Make(Format(WRITE_S, half, x.R(rt)));
        }

        return x.Undefined(BAD_TRANSFER);
    }

    private static Lifted _Coprocessor(Ctx x)
    {
        var cp = x.Rs;
        if (cp == SYSTEM_CONTROL)
        {
            if (!x.RegisterShift) throw _Unsupported("cdp p15");

            var crn = x.Rn;
            var opc2 = x.MediaSubOp;
            var crm = x.Rm;
            var rt = x.Rd;
            if (x.Load && crn == TLS_REGISTER && crm == 0 && opc2 == TLS_READ) return x.Make(Format(READ_TLS, rt));

            if (!x.Load && crn == CACHE_REGISTER) return x.Make(BARRIER);

            throw _Unsupported($"p15 c{crn} c{crm} {opc2}");
        }

        if (cp != VFP_SINGLE && cp != VFP_DOUBLE) throw _Unsupported($"coprocessor p{cp}");

        var dbl = cp == VFP_DOUBLE;

        if (x.RegisterShift) return _VfpTransfer(x, dbl, x.Rd);

        return _VfpDataProcessing(x, dbl);
    }

    private static int _SingleIndex(int index, bool high) => Combine(ShiftLeft(index, SET_BIT), high ? SET_BIT : CLEAR_BIT);

    private static int _VfpIndex(bool dbl, int index, bool high) =>
        dbl ? index : _SingleIndex(index, high);

    private static Lifted _VfpExtension(Ctx x, bool dbl, int vd, int vm,
        Func<Func<object, object, object, string>, Lifted> Vec, Func<object, string> Get,
        Func<object, string, string> Set, string t)
    {
        var ext = x.Rn;
        var n = x.NHigh;
        var conversion = ext == VCVT_TO_INT ? TO_INT : TO_UINT;
        var toZero = n ? TRUE : FALSE;
        switch (ext)
        {
            case VMOV:
                return n ? Vec((d, _, m) => Set(d, Format(ABSOLUTE, t, Get(m)))) : Vec((d, _, m) => Set(d, Get(m)));
            case VNEG:
                return n ? Vec((d, _, m) => Set(d, Format(SQUARE_ROOT, t, Get(m)))) : Vec((d, _, m) => Set(d, Format(NEGATE, Get(m))));
            case VCMP:
                return x.Make(Format(FLOAT_COMPARE, Get(vd), Get(vm)));
            case VCMP_ZERO:
                return x.Make(Format(COMPARE_ZERO, Get(vd)));
            case VCVT when n:
            {
                if (dbl)
                {
                    var sd = _SingleIndex(x.Rd, x.Byte);
                    return x.Make(Format(AS_SINGLE, sd, Get(vm)));
                }

                var dd = x.Rd;
                return x.Make(Format(AS_DOUBLE, dd, Get(vm)));
            }
            case VCVT_FROM_INT:
            {
                var sm = _SingleIndex(x.Rm, x.XHigh);
                var src = Format(n ? SIGNED_INT : UNSIGNED_INT, sm);
                return x.Make(Set(vd, Format(CAST, t, src)));
            }
            case VCVT_TO_UINT:
            case VCVT_TO_INT:
            {
                var sd = _SingleIndex(x.Rd, x.Byte);
                return x.Make(Format(CONVERT, sd, conversion, Get(vm), toZero));
            }
            default:
                throw _Unsupported($"vfp extension {ext}");
        }
    }

    private static int _VfpOpcode(Ctx x)
    {
        var upper = Combine(x.Add ? VFP_NEGATE : CLEAR_BIT, x.WriteBack ? VFP_MULTIPLY : CLEAR_BIT);
        var op = Combine(upper, Combine(x.Load ? VFP_ADD : CLEAR_BIT, x.YHigh ? VFP_SUBTRACT : CLEAR_BIT));
        return op;
    }

    private static bool _UsesHighDouble(Ctx x, int op, bool dbl)
    {
        if (op != VFP_EXT) return dbl && x.Byte;

        return x.Rn switch
        {
            VCVT_TO_UINT or VCVT_TO_INT => dbl && x.XHigh,
            VCVT when x.NHigh => dbl ? x.XHigh : x.Byte,
            _ => dbl && x.Byte,
        };
    }

    private static Lifted _VfpDataProcessing(Ctx x, bool dbl)
    {
        var op = _VfpOpcode(x);
        if (_UsesHighDouble(x, op, dbl)) throw _Unsupported("d16+");

        var vd = _VfpIndex(dbl, x.Rd, x.Byte);
        var vn = _VfpIndex(dbl, x.Rn, x.NHigh);
        var vm = _VfpIndex(dbl, x.Rm, x.XHigh);

        string Get(object r) => dbl ? Format(DOUBLE_VALUE, r) : Format(SINGLE_VALUE, r);
        string Set(object r, string v) => dbl ? Format(SET_DOUBLE, r, v) : Format(SET_SINGLE, r, v);
        var t = dbl ? DOUBLE_TYPE : SINGLE_TYPE;

        var bank = dbl ? DOUBLE_BANK : SINGLE_BANK;
        Lifted Vec(Func<object, object, object, string> body)
        {
            var scalar = body(vd, vn, vm);
            if (vd < bank) return x.Make(scalar);

            string W(int r) => Format(WRAP_REGISTER, Without(r, bank - 1), r, bank - 1);
            var mExpr = vm < bank ? vm.ToString() : W(vm);
            return x.Make(Format(VECTOR, scalar, body(W(vd), W(vn), mExpr)));
        }

        switch (op)
        {
            case VMLA: return Vec((d, nn, m) => Set(d, Format(MAC, Get(d), Get(nn), Get(m))));
            case VMLS: return Vec((d, nn, m) => Set(d, Format(MSC, Get(d), Get(nn), Get(m))));
            case VNMLS: return Vec((d, nn, m) => Set(d, Format(NEG_MAC, Get(d), Get(nn), Get(m))));
            case VNMLA: return Vec((d, nn, m) => Set(d, Format(NEG_MSC, Get(d), Get(nn), Get(m))));
            case VMUL: return Vec((d, nn, m) => Set(d, Format(FLOAT_PRODUCT, Get(nn), Get(m))));
            case VNMUL: return Vec((d, nn, m) => Set(d, Format(FLOAT_NEG_PRODUCT, Get(nn), Get(m))));
            case VADD: return Vec((d, nn, m) => Set(d, Format(SUM, Get(nn), Get(m))));
            case VSUB: return Vec((d, nn, m) => Set(d, Format(DIFFERENCE, Get(nn), Get(m))));
            case VDIV: return Vec((d, nn, m) => Set(d, Format(QUOTIENT, Get(nn), Get(m))));
            case VFP_EXT: break;
            default: throw _Unsupported(BAD_VFP);
        }

        return _VfpExtension(x, dbl, vd, vm, Vec, Get, Set, t);
    }
}
