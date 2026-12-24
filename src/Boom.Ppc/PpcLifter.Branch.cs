using static System.String;

namespace Boom.Ppc;

public static partial class PpcLifter
{
    private static PpcLifted _Branch(Ctx x)
    {
        var li = BitHelper.BranchOffset(x.W);
        var abs = BitHelper.Absolute(x.W);
        var target = abs ? (uint)li : (uint)(x.Addr + li);
        var link = BitHelper.Link(x.W);
        var code = link ? Format(LINK_ADDRESS, _Hex(x.Addr + PpcLifted.INSTRUCTION_SIZE)) : string.Empty;
        if (!x.Image.ImportCalls.TryGetValue(x.Addr, out var import))
            return x.Make(code, link ? PpcFlow.Call : PpcFlow.Jump, target);

        var name = Format(IMPORT, import.Library, import.Name);
        return x.Make(code, PpcFlow.ImportCall, import: name, note: link ? null : TAIL_CALL);
    }

    private static (string Code, string? Cond) _BranchCondition(int bo, int bi)
    {
        var code = string.Empty;
        var parts = new List<string>();
        if (BitHelper.TestCounter(bo))
        {
            code = DECREMENT;
            parts.Add(BitHelper.CounterZero(bo) ? COUNTER_ZERO : COUNTER_NONZERO);
        }

        if (BitHelper.TestCondition(bo))
        {
            var test = BitHelper.ConditionSet(bo) ? CONDITION_SET : CONDITION_CLEAR;
            parts.Add(Format(test, _Hex(BitHelper.CrBit(bi))));
        }

        return (code, parts.Count == 0 ? null : string.Join(CONJUNCTION, parts));
    }

    private static PpcLifted _BranchConditional(Ctx x)
    {
        var bd = BitHelper.ConditionalOffset(x.W);
        var abs = BitHelper.Absolute(x.W);
        var link = BitHelper.Link(x.W);
        var target = abs ? (uint)(int)bd : (uint)(x.Addr + bd);
        var (code, cond) = _BranchCondition(x.D, x.A);
        if (link) return x.Make(code + Format(LINK_ADDRESS, _Hex(x.Addr + PpcLifted.INSTRUCTION_SIZE)), PpcFlow.Call, target, cond);

        return x.Make(code, PpcFlow.Jump, target, cond);
    }

    private static PpcLifted _ConditionRegister(Ctx x)
    {
        var d = x.D;
        var a = x.A;
        var b = x.B;
        string CrBit(int n) => Format(CR_BIT, LAST_BIT - n);
        string SetBit(string v) => Format(WRITE_CR_BIT, _Hex(BitHelper.CrBit(d)), v, LAST_BIT - d);
        switch (x.Xo10)
        {
            case MCRF: return x.Make(Format(COPY_FIELD, BitHelper.CrField(d), BitHelper.CrField(a)));
            case BCLR:
            {
                var (code, cond) = _BranchCondition(d, a);
                var link = BitHelper.Link(x.W);
                if (link) return x.Make(code + Format(LINK_FROM_LR, _Hex(x.Addr + PpcLifted.INSTRUCTION_SIZE)), PpcFlow.IndirectCall, NO_TARGET, cond);

                return x.Make(code + TARGET_LR, PpcFlow.Return, NO_TARGET, cond);
            }

            case BCCTR:
            {
                if (BitHelper.TestCounter(d)) throw _No("bcctr with ctr decrement");

                var (code, cond) = _BranchCondition(d, a);
                var link = BitHelper.Link(x.W);
                if (link) return x.Make(code + Format(LINK_FROM_CTR, _Hex(x.Addr + PpcLifted.INSTRUCTION_SIZE)), PpcFlow.IndirectCall, NO_TARGET, cond);

                return x.Make(code + TARGET_CTR, PpcFlow.IndirectJump, NO_TARGET, cond);
            }

            case ISYNC: return x.Make(INSTRUCTION_SYNC);
            case CRAND: return x.Make(SetBit(Format(BIT_AND, CrBit(a), CrBit(b))));
            case CRANDC: return x.Make(SetBit(Format(CONDITION_AND_NOT, CrBit(a), CrBit(b))));
            case CREQV: return x.Make(SetBit(Format(CONDITION_EQUIVALENT, CrBit(a), CrBit(b))));
            case CRNAND: return x.Make(SetBit(Format(CONDITION_NAND, CrBit(a), CrBit(b))));
            case CRNOR: return x.Make(SetBit(Format(CONDITION_NOR, CrBit(a), CrBit(b))));
            case CROR: return x.Make(SetBit(Format(BIT_OR, CrBit(a), CrBit(b))));
            case CRORC: return x.Make(SetBit(Format(CONDITION_OR_NOT, CrBit(a), CrBit(b))));
            case CRXOR: return x.Make(SetBit(Format(BIT_XOR, CrBit(a), CrBit(b))));
            default: throw _No($"op19 xo {x.Xo10}");
        }
    }
}
