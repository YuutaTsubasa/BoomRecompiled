using static BitHelper;
using static Boom.Arm.ArmFields;
using static Boom.Arm.Emit;
using static System.String;
using System.Text;

namespace Boom.Arm;

public static partial class ArmLifter
{
    private static Lifted _WordTransfer(Ctx x, StringBuilder sb, bool register, bool writeback)
    {
        var update = writeback ? Format(WRITE_BACK, x.Rn) : string.Empty;
        if (!x.Load)
        {
            var value = Read(x.Rd, x.Pc + ARM_SIZE);
            sb.AppendFormat(x.Byte ? STORE_BYTE : STORE_WORD, value);
            return x.Make(sb.Append(update).Append(CLOSE_BLOCK).ToString());
        }

        sb.Append(x.Byte ? READ_BYTE : READ_WORD).Append(update);
        if (x.Rd != PC) return x.Make(sb.AppendFormat(LOAD_RESULT, Reg(x.Rd)).ToString());

        var isReturn = x.Rn == SP && !x.PreIndex && x.Add && !register && x.Offset >= WORD_SIZE;
        return x.Make(sb.Append(VALUE_TO_PC).ToString(), isReturn ? Flow.Return : Flow.IndirectJump, NO_TARGET, LOAD_PC);
    }

    private static Lifted _LoadStore(Ctx x, bool register)
    {
        var p = x.PreIndex;
        var u = x.Add;
        var w = x.WriteBack;
        var rn = x.Rn;
        var sb = new StringBuilder(BLOCK);

        if (!register && _Literal(x) is { } literal) return literal;

        var offset = Hex((uint)x.Offset);
        if (register)
        {
            sb.AppendFormat(SET_M, x.R(x.Rm));
            (offset, _) = ShiftImm(x.ShiftType, x.ShiftAmount, SHIFT_SOURCE);
        }

        sb.Append(Format(ADDRESS, x.R(rn), (u ? PLUS : MINUS), offset, (p ? UPDATED_ADDRESS : BASE)));
        var writeback = (!p || w) && rn != PC;
        return _WordTransfer(x, sb, register, writeback);
    }

    private static Lifted _ExtraTransfer(Ctx x, StringBuilder sb, bool writeback)
    {
        var load = x.Load;
        var sh = x.ShiftType;
        var update = writeback ? Format(WRITE_BACK, x.Rn) : string.Empty;
        var rt = x.Rd;
        if (load)
        {
            var read = sh switch
            {
                HALF_TRANSFER => READ_HALF,
                SIGNED_BYTE => READ_SIGNED_BYTE,
                _ => READ_SIGNED_HALF,
            };
            sb.Append(read);
            sb.Append(update);
            sb.Append(Format(EXTRA_RESULT, rt));
        }
        else if (sh == HALF_TRANSFER)
        {
            sb.Append(Format(STORE_HALF, rt));
            sb.Append(update);
            sb.Append(CLOSE_BLOCK);
        }
        else if (sh == SIGNED_BYTE)
        {
            if (HasAny(rt, UNALIGNED) || rt == LR) throw _Unsupported("ldrd odd register");

            sb.Append(READ_DOUBLE);
            sb.Append(update);
            sb.Append(Format(DOUBLE_RESULT, rt, rt + 1));
        }
        else
        {
            if (HasAny(rt, UNALIGNED) || rt == LR) throw _Unsupported("strd odd register");

            sb.Append(Format(STORE_DOUBLE, rt, rt + 1));
            sb.Append(update);
            sb.Append(CLOSE_BLOCK);
        }

        return x.Make(sb.ToString());
    }

    private static Lifted _ExtraLoadStore(Ctx x)
    {
        var p = x.PreIndex;
        var u = x.Add;
        var imm = x.Byte;
        var w = x.WriteBack;
        var rn = x.Rn;
        var rt = x.Rd;
        var offset = imm ? Hex((uint)Combine(ShiftLeft(x.Rs, NIBBLE_WIDTH), x.Rm)) : x.R(x.Rm);
        var sb = new StringBuilder(Format(EXTRA_ADDRESS, x.R(rn), (u ? PLUS : MINUS), offset, (p ? UPDATED_ADDRESS : BASE)));
        var writeback = (!p || w) && rn != PC;
        if (rt == PC) throw _Unsupported("extra load/store with pc");

        return _ExtraTransfer(x, sb, writeback);
    }

    private static Lifted _LoadStoreMultiple(Ctx x)
    {
        var p = x.PreIndex;
        var u = x.Add;
        if (x.Byte) throw _Unsupported("ldm/stm with S bit");

        var w = x.WriteBack;
        var load = x.Load;
        var rn = x.Rn;
        var list = x.RegisterList;
        if (list == 0 || rn == PC) throw _Unsupported("ldm/stm form");

        var count = System.Numerics.BitOperations.PopCount((uint)list);
        var bytes = (uint)(count * WORD_SIZE);
        var start = (p, u) switch
        {
            (false, true) => BASE,
            (true, true) => BASE_NEXT,
            (false, false) => Format(BASE_MINUS, Hex(bytes - WORD_SIZE)),
            _ => Format(BASE_MINUS, Hex(bytes)),
        };
        var final = u ? Format(BASE_PLUS, Hex(bytes)) : Format(BASE_MINUS, Hex(bytes));
        var sb = new StringBuilder(Format(MULTIPLE_ADDRESS, rn, start));
        var update = w ? Format(FINAL_ADDRESS, rn, final) : string.Empty;
        var registers = Registers(list, REGISTER_COUNT);
        if (!load)
        {
            string Value(int i) => i == rn ? BASE : Read(i, x.Pc + ARM_SIZE);
            registers.Aggregate(sb, (builder, i) => builder.AppendFormat(STORE_NEXT, Value(i)));
            return x.Make(sb.Append(update).Append(CLOSE_BLOCK).ToString());
        }

        sb.Append(update);
        registers.Aggregate(sb, (builder, i) => builder.Append(i == PC ? READ_PC : Format(READ_NEXT, i)));
        sb.Append(CLOSE_BLOCK);
        if (!HasAny(list, PC_MASK)) return x.Make(sb.ToString());

        var isReturn = rn == SP && w && u && !p;
        return x.Make(sb.ToString(), isReturn ? Flow.Return : Flow.IndirectJump, NO_TARGET, Format(LDM_NOTE, RegList(list)));
    }

    private static Lifted _Swap(Ctx x)
    {
        var rn = x.R(x.Rn);
        var rt = x.Rd;
        var rt2 = x.R(x.Rm);
        return x.Byte
            ? x.Make(Format(SWAP_BYTE, rn, rt2, rt))
            : x.Make(Format(SWAP_WORD, rn, rt2, rt));
    }

    private static Lifted _Exclusive(Ctx x)
    {
        var op = x.SubOp;
        var rn = x.R(x.Rn);
        var rd = x.Rd;
        var rt = x.Rm;
        return op switch
        {
            LDREX => x.Make(Format(EXCLUSIVE_READ_WORD, rd, rn)),
            STREX => x.Make(Format(EXCLUSIVE_WRITE_WORD, rd, rn, rt)),
            LDREXD => x.Make(Format(EXCLUSIVE_READ_DOUBLE, rn, rd, rd + 1)),
            STREXD => x.Make(Format(EXCLUSIVE_WRITE_DOUBLE, rd, rn, rt + 1, rt)),
            LDREXB => x.Make(Format(EXCLUSIVE_READ_BYTE, rd, rn)),
            STREXB => x.Make(Format(EXCLUSIVE_WRITE_BYTE, rd, rn, rt)),
            LDREXH => x.Make(Format(EXCLUSIVE_READ_HALF, rd, rn)),
            _ => x.Make(Format(EXCLUSIVE_WRITE_HALF, rd, rn, rt)),
        };
    }
}
