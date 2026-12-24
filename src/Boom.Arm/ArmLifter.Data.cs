using static BitHelper;
using static Boom.Arm.ArmFields;
using static Boom.Arm.Emit;
using static System.String;
using System.Text;

namespace Boom.Arm;

public static partial class ArmLifter
{
    private static readonly string[] DP_NAMES = ["and", "eor", "sub", "rsb", "add", "adc", "sbc", "rsc", "tst", "teq", "cmp", "cmn", "orr", "mov", "bic", "mvn"];

    private static (string Value, string Carry) _Operand(Ctx x, StringBuilder sb, bool immediate)
    {
        string op2;
        string carry;

        if (immediate)
        {
            var rot = x.Rs * ROTATION_UNIT;
            var value = uint.RotateRight((uint)x.Immediate, rot);
            op2 = Hex(value);
            var top = ShiftRight(value, SIGN_BIT) != 0 ? TRUE : FALSE;
            carry = rot == 0 ? CARRY : top;
        }
        else if (!x.RegisterShift)
        {
            var rm = x.Rm;
            sb.Append(Format(SET_M, x.R(rm)));
            (op2, carry) = ShiftImm(x.ShiftType, x.ShiftAmount, SHIFT_SOURCE);
        }
        else
        {
            var rm = x.Rm;
            var rs = x.Rs;
            sb.Append(Format(SHIFT_REGISTER, Read(rm, x.Pc + ARM_SIZE), x.ShiftType, x.R(rs)));
            op2 = SHIFTED;
            carry = SHIFT_CARRY;
        }

        return (op2, carry);
    }

    private static bool _Logical(int op) => op is AND or EOR or TST or TEQ or ORR or MOV or BIC or MVN;

    private static string _Alu(int op, bool s, string n)
    {
        string Arithmetic(string flags, string plain) => Format(s ? flags : plain, n);
        return op switch
        {
            AND or TST => Format(BIT_AND, n),
            EOR or TEQ => Format(BIT_XOR, n),
            SUB or CMP => Arithmetic(SUB_FLAGS, SUBTRACT),
            RSB => Arithmetic(REVERSE_FLAGS, REVERSE_SUBTRACT),
            ADD_OP or CMN => Arithmetic(ADD_FLAGS, ADD),
            ADC => Arithmetic(ADC_FLAGS, ADD_CARRY),
            SBC => Arithmetic(SBC_FLAGS, SUB_CARRY),
            RSC => Arithmetic(RSC_FLAGS, REVERSE_CARRY),
            ORR => Format(BIT_OR, n),
            MOV => OPERAND,
            BIC => Format(CLEAR_BITS, n),
            _ => COMPLEMENT,
        };
    }

    private static Lifted _WriteResult(Ctx x, StringBuilder sb, bool immediate)
    {
        var op = x.DataOp;
        var s = x.Load;
        var rd = x.Rd;
        var test = op is >= TST and <= CMN;
        if (test && !s) throw _Unsupported("dp test without S");

        if (!test && rd == PC)
        {
            if (s) throw _Unsupported("dp to pc with S (exception return)");

            sb.Append(RESULT_TO_PC);
            var isReturn = op == MOV && !immediate && !x.RegisterShift && x.Rm == LR && x.Shift == 0;
            return x.Make(sb.ToString(), isReturn ? Flow.Return : Flow.IndirectJump, NO_TARGET, DP_NAMES[op] + PC_SUFFIX);
        }

        if (!test) sb.Append(Format(STORE_RESULT, Reg(rd)));
        sb.Append(CLOSE_BLOCK);
        return x.Make(sb.ToString());
    }

    private static Lifted _DataProcessing(Ctx x, bool immediate)
    {
        var op = x.DataOp;
        var s = x.Load;
        var rn = x.Rn;
        var sb = new StringBuilder(BLOCK);
        var (op2, carry) = _Operand(x, sb, immediate);
        var pc = immediate || !x.RegisterShift ? x.Pc : x.Pc + ARM_SIZE;
        var n = Read(rn, pc);
        sb.Append(Format(SET_OPERAND, op2));
        var logical = _Logical(op);
        var result = _Alu(op, s, n);
        sb.Append(Format(SET_RESULT, result));
        if (s && logical)
        {
            sb.Append(SetNZ(RESULT));
            if (carry != CARRY) sb.Append(Format(WRITE_CARRY, carry));
            sb.Append(SPACE);
        }

        return _WriteResult(x, sb, immediate);
    }

    private static Lifted _MsrImmediate(Ctx x)
    {
        var mask = x.Rn;
        if (mask == 0 && !x.Byte)
        {
            return x.Immediate switch
            {
                NOP_OP => x.Make(NOP),
                YIELD_OP => x.Make(YIELD),
                WFE => x.Make(WAIT_EVENT),
                WFI => x.Make(WAIT_INTERRUPT),
                SEV => x.Make(SEND_EVENT),
                _ => x.Make(HINT),
            };
        }

        if (x.Byte) throw _Unsupported("msr spsr");

        var value = uint.RotateRight((uint)x.Immediate, x.Rs * ROTATION_UNIT);
        return x.Make(Format(WRITE_CPSR, Hex(value), mask));
    }

    private static Lifted _SaturatingOrMultiply(Ctx x)
    {
        var insn = x.Insn;
        if (Mask(insn, SATURATING_MASK) == SATURATING)
        {
            var rd = Reg(x.Rd);
            var rm = x.R(x.Rm);
            var rn = x.R(x.Rn);
            return x.HalfOp switch
            {
                QADD => x.Make(Format(SAT_ADD, rd, rm, rn)),
                QSUB => x.Make(Format(SAT_SUB, rd, rm, rn)),
                QDADD => x.Make(Format(SAT_DOUBLE_ADD, rd, rm, rn, rn)),
                _ => x.Make(Format(SAT_DOUBLE_SUB, rd, rm, rn, rn)),
            };
        }

        if (Mask(insn, BKPT_MASK) == BKPT) return x.Make(Format(BREAKPOINT, Hex(x.Addr)), Flow.Undefined, NO_TARGET, BREAK_NOTE);

        if (Mask(insn, HALF_MULTIPLY_OP_MASK) == HALF_MULTIPLY_OP) return _HalfwordMultiply(x);

        return x.Undefined(UNSUPPORTED_MISC);
    }

    private static Lifted _Misc(Ctx x)
    {
        var insn = x.Insn;
        if (Mask(insn, BX_MASK) == BX)
        {
            var rm = x.Rm;
            return x.Make(Format(NEXT_ADDRESS, x.R(rm)), rm == LR ? Flow.Return : Flow.IndirectJump, NO_TARGET, Format(BX_NOTE, rm));
        }

        if (Mask(insn, BLX_REG_MASK) == BLX_REG)
        {
            var rm = x.Rm;
            return x.Make(Format(NEXT_LINK, x.R(rm), Hex(x.Addr + ARM_SIZE)), Flow.IndirectCall, NO_TARGET, Format(BLX_NOTE, rm));
        }

        if (Mask(insn, CLZ_MASK) == CLZ)
            return x.Make(Format(LEADING_ZEROS, Reg(x.Rd), x.R(x.Rm)));

        if (Mask(insn, MRS_MASK) == MRS)
        {
            if (x.Byte) throw _Unsupported("mrs spsr");

            return x.Make(Format(READ_CPSR, Reg(x.Rd)));
        }

        if (Mask(insn, MSR_REG_MASK) == MSR_REG)
        {
            if (x.Byte) throw _Unsupported("msr spsr");

            return x.Make(Format(WRITE_CPSR, x.R(x.Rm), x.Rn));
        }

        return _SaturatingOrMultiply(x);
    }
}
