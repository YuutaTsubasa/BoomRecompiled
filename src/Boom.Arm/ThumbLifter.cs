using static BitHelper;
using static Boom.Arm.ArmFields;
using static Boom.Arm.Emit;
using static System.String;
using System.Text;

namespace Boom.Arm;

public static partial class ThumbLifter
{
    private static bool _PoppedReturn(CodeImage Image, uint Address, int rx)
    {
        if (rx >= LOW_REGISTERS || !Image.InText(Address - THUMB_PC_BIAS)) return false;

        var pop = (ushort)Combine(POP, SignedFlag(rx));
        var prev = Image.Read16(Address - THUMB_SIZE);
        return prev == pop || (Mask(prev, ADJUST_MASK) == ADJUST_STACK && Image.Read16(Address - THUMB_PC_BIAS) == pop);
    }

    public static Lifted Lift(CodeImage image, uint addr) =>
        new Instruction(image, addr, image.Read16(addr)).Decode();

    private readonly record struct Instruction(CodeImage Image, uint Address, ushort Word)
    {
        private uint Pc => Address + THUMB_PC_BIAS;
        private int Destination => Mask(Word, LOW_REGISTER_MASK);
        private int Source => Extract(Word, SOURCE_SHIFT, LOW_REGISTER_MASK);
        private int Operation => Extract(Word, OP_SHIFT, OP_MASK);
        private int ImmediateRegister => Extract(Word, IMM_REGISTER_SHIFT, LOW_REGISTER_MASK);
        private int Offset => Extract(Word, OFFSET_SHIFT, OFFSET_MASK);
        private int OffsetRegister => Extract(Word, OFFSET_SHIFT, LOW_REGISTER_MASK);
        private int Condition => Extract(Word, IMM_REGISTER_SHIFT, REGISTER_MASK);
        private int AluOpcode => Extract(Word, OFFSET_SHIFT, REGISTER_MASK);
        private int HighOpcode => Extract(Word, IMM_REGISTER_SHIFT, OP_MASK);
        private int TransferOpcode => Extract(Word, TRANSFER_SHIFT, LOW_REGISTER_MASK);

        private Lifted _Make(string code, Flow flow = Flow.Next, uint target = 0,
            string? note = null, int cond = Lifted.ALWAYS, int size = THUMB_SIZE) =>
            new(Address, size, true, cond, code, flow, target, note);

        private Lifted _Undefined(string why) =>
            new(Address, THUMB_SIZE, true, Lifted.ALWAYS,
                Format(UNDEFINED, Hex(Address), Hex(Word), why), Flow.Undefined, NO_TARGET, why);

        private string _R(int n) => Read(n, Pc);

        public Lifted Decode() => ShiftRight(Word, GROUP_SHIFT) switch
        {
            SHIFT_GROUP => _Shift(),
            IMMEDIATE_GROUP => _Immediate(),
            REGISTER_GROUP => _Register(),
            OFFSET_GROUP => _Offset(),
            HALF_GROUP => _Half(),
            ADDRESS_GROUP => _Address(),
            MULTIPLE_GROUP => _Multiple(),
            _ => _Branch()
        };

        private Lifted _Shift()
        {
            var op = Operation;
            if (op == ADD_SUB)
            {
                var rn = Source;
                var imm = OffsetRegister;
                var operand = HasAny(Word, DATA_IMMEDIATE) ? Hex((uint)imm) : Format(REGISTER, imm);
                return !HasAny(Word, SUBTRACT)
                    ? _Make(Format(ADD, Destination, rn, operand))
                    : _Make(Format(SUB, Destination, rn, operand));
            }

            var amount = Offset;
            var (value, carry) = ShiftImm(op, amount, SHIFT_SOURCE);
            var carryCode = carry == CARRY ? string.Empty : Format(WRITE_CARRY, carry);
            return _Make(Format(SHIFT_IMMEDIATE, Source, value, SetNZ(RESULT), carryCode, Destination));
        }

        private Lifted _Immediate()
        {
            var r = ImmediateRegister;
            var imm = Hex((uint)Mask(Word, IMMEDIATE_MASK));
            return Operation switch
            {
                MOV_IMM => _Make(Format(MOV_IMMEDIATE, imm, r, SetNZ(RESULT))),
                CMP_IMM => _Make(Format(COMPARE_IMMEDIATE, r, imm)),
                ADD_IMM => _Make(Format(ADD, r, r, imm)),
                _ => _Make(Format(SUB, r, r, imm)),
            };
        }

        private Lifted _Register()
        {
            if (Mask(Word, OPERATION_MASK) == ALU) return _Alu(AluOpcode, Destination, Source);

            if (Mask(Word, OPERATION_MASK) == HIGH_REGISTER) return _High();

            if (Mask(Word, PREFIX_MASK) == LOAD_LITERAL) return _Literal();

            return _Transfer();
        }

        private Lifted _High()
        {
            var hd = Combine(Destination, Extract(Word, HIGH_SHIFT, LOW_REGISTERS));
            var hm = Extract(Word, SOURCE_SHIFT, REGISTER_MASK);
            switch (HighOpcode)
            {
                case ADD_HIGH:
                    if (hd == PC) return _Make(Format(ADD_PC, _R(PC), _R(hm)), Flow.IndirectJump, NO_TARGET, ADD_PC_NOTE);

                    return _Make(Format(SUM, hd, _R(hd), _R(hm)));
                case CMP_HIGH:
                    return _Make(Format(COMPARE, _R(hd), _R(hm)));
                case MOV_HIGH:
                    if (hd == PC)
                    {
                        var isReturn = hm == LR;
                        return _Make(Format(NEXT_THUMB, _R(hm)), isReturn ? Flow.Return : Flow.IndirectJump, NO_TARGET, Format(MOV_PC_NOTE, hm));
                    }

                    return _Make(Format(ASSIGN, hd, _R(hm)));
                default:
                    return !HasAny(Word, LINK_FLAG)
                        ? _Make(Format(NEXT_ADDRESS, _R(hm)), hm == LR || _PoppedReturn(Image, Address, hm) ? Flow.Return : Flow.IndirectJump, NO_TARGET, Format(BX_NOTE, hm))
                        : _Make(Format(NEXT_LINK, _R(hm), Hex(Combine(Address + THUMB_SIZE, THUMB_TAG))), Flow.IndirectCall, NO_TARGET, Format(BLX_NOTE, hm));
            }
        }

        private Lifted _Literal()
        {
            var literal = (Without(Pc, WORD_ALIGNMENT) + (uint)(Mask(Word, IMMEDIATE_MASK) * WORD_SIZE));
            var r = ImmediateRegister;
            if (Image.InText(literal) && Image.Contains(literal, WORD_SIZE))
                return _Make(Format(LITERAL, r, Hex(Image.Read32(literal)), literal), Flow.Next, NO_TARGET, Format(LITERAL_NOTE, literal));

            return _Make(Format(READ_WORD, r, Hex(literal)));
        }

        private Lifted _Transfer()
        {
            var rm = OffsetRegister;
            var a = Format(ADDRESS, Source, rm);
            return TransferOpcode switch
            {
                STR => _Make(Format(STORE_WORD, a, Destination)),
                STRH => _Make(Format(STORE_HALF, a, Destination)),
                STRB => _Make(Format(STORE_BYTE, a, Destination)),
                LDRSB => _Make(Format(READ_SIGNED_BYTE, Destination, a)),
                LDR => _Make(Format(READ_WORD, Destination, a)),
                LDRH => _Make(Format(READ_HALF, Destination, a)),
                LDRB => _Make(Format(READ_BYTE, Destination, a)),
                _ => _Make(Format(READ_SIGNED_HALF, Destination, a)),
            };
        }

        private Lifted _Offset()
        {
            var imm = (uint)Offset;
            var isByte = HasAny(Word, GROUP_FLAG);
            var load = HasAny(Word, LOAD_FLAG);
            var a = Format(ADD_OFFSET, Source, Hex(isByte ? imm : imm * WORD_SIZE));
            return (isByte, load) switch
            {
                (false, false) => _Make(Format(STORE_WORD, a, Destination)),
                (false, true) => _Make(Format(READ_WORD, Destination, a)),
                (true, false) => _Make(Format(STORE_BYTE, a, Destination)),
                _ => _Make(Format(READ_BYTE, Destination, a)),
            };
        }

        private Lifted _Half()
        {
            if (!HasAny(Word, GROUP_FLAG))
            {
                var a = Format(ADD_OFFSET, Source, Hex((uint)Offset * HALF_SIZE));
                return HasAny(Word, LOAD_FLAG) ? _Make(Format(READ_HALF, Destination, a)) : _Make(Format(STORE_HALF, a, Destination));
            }

            var r = ImmediateRegister;
            var sp = Format(STACK_OFFSET, Hex((uint)Mask(Word, IMMEDIATE_MASK) * WORD_SIZE));
            return HasAny(Word, LOAD_FLAG) ? _Make(Format(READ_WORD, r, sp)) : _Make(Format(STORE_WORD, sp, r));
        }

        private Lifted _Address()
        {
            if (!HasAny(Word, GROUP_FLAG))
            {
                var r = ImmediateRegister;
                var imm = (uint)Mask(Word, IMMEDIATE_MASK) * WORD_SIZE;
                return !HasAny(Word, LOAD_FLAG) ? _Make(Format(ASSIGN, r, Hex(Without(Pc, WORD_ALIGNMENT) + imm))) : _Make(Format(STACK_ADDRESS, r, Hex(imm)));
            }

            return _Misc();
        }

        private Lifted _Multiple()
        {
            if (!HasAny(Word, GROUP_FLAG))
            {
                var rn = ImmediateRegister;
                var list = Mask(Word, IMMEDIATE_MASK);
                var load = HasAny(Word, LOAD_FLAG);
                var sb = new System.Text.StringBuilder(Format(MULTIPLE_ADDRESS, rn));
                Registers(list, LOW_REGISTERS).Aggregate(sb, (builder, i) =>
                    builder.AppendFormat(load ? READ_NEXT : STORE_NEXT, i));
                if (!load || !HasAny(list, SignedFlag(rn))) sb.Append(Format(WRITE_BACK, rn));
                return _Make(sb.Append(CLOSE_BLOCK).ToString());
            }

            var cond = Condition;
            if (cond == SVC_CONDITION) return _Make(Format(SVC, Hex((uint)Mask(Word, IMMEDIATE_MASK))));

            if (cond == UDF_CONDITION) return _Undefined(UDF);

            var offset = (sbyte)Mask(Word, IMMEDIATE_MASK) * HALF_SIZE;
            return _Make(string.Empty, Flow.Jump, Combine((uint)(Pc + offset), THUMB_TAG), null, cond);
        }

        private Lifted _Branch()
        {
            var kind = Operation;
            if (kind == 0)
            {
                var offset = ShiftRight(ShiftLeft(Mask(Word, BRANCH_MASK), SIGN_EXTEND_SHIFT), BRANCH_SHIFT);
                return _Make(string.Empty, Flow.Jump, Combine((uint)(Pc + offset), THUMB_TAG));
            }

            if (kind == LINK_PREFIX)
            {
                if (!Image.Contains(Address + THUMB_SIZE, THUMB_SIZE)) return _Undefined(PREFIX_AT_END);

                var next = Image.Read16(Address + THUMB_SIZE);
                var hiOffset = ShiftRight(ShiftLeft(Mask(Word, BRANCH_MASK), SIGN_EXTEND_SHIFT), LINK_SHIFT);
                var lo = ShiftLeft(Mask(next, BRANCH_MASK), HALF_SHIFT);
                var baseAddr = (uint)(Pc + hiOffset);
                if (Mask(next, PREFIX_MASK) == PREFIX_MASK)
                    return _Make(Format(LINK, Hex(Combine(Address + THUMB_PC_BIAS, THUMB_TAG))), Flow.Call, Combine((uint)(baseAddr + lo), THUMB_TAG), null, Lifted.ALWAYS, THUMB_PC_BIAS);

                if (Mask(next, PREFIX_MASK) == BLX_SUFFIX)
                    return _Make(Format(LINK, Hex(Combine(Address + THUMB_PC_BIAS, THUMB_TAG))), Flow.Call, Without((uint)(baseAddr + lo), WORD_ALIGNMENT), null, Lifted.ALWAYS, THUMB_PC_BIAS);

                return _Undefined(MISSING_SUFFIX);
            }

            return _Undefined(MISSING_PREFIX);
        }

        private Lifted _Alu(int op, int d, int m)
        {
            string Logic(string expr) => Format(MOV_IMMEDIATE, expr, d, SetNZ(RESULT));
            return op switch
            {
                AND => _Make(Logic(Format(BIT_AND, d, m))),
                EOR => _Make(Logic(Format(BIT_XOR, d, m))),
                LSL_REG => _Make(Format(SHIFT_LEFT, d, m, d, SetNZ(RESULT))),
                LSR_REG => _Make(Format(SHIFT_RIGHT, d, m, d, SetNZ(RESULT))),
                ASR_REG => _Make(Format(SHIFT_ARITHMETIC, d, m, d, SetNZ(RESULT))),
                ADC_OP => _Make(Format(ADC, d, d, m)),
                SBC_OP => _Make(Format(SBC, d, d, m)),
                ROR => _Make(Format(ROTATE, d, m, d, SetNZ(RESULT))),
                TST => _Make(Format(TEST, d, m, SetNZ(RESULT))),
                NEG => _Make(Format(NEGATE, d, m)),
                CMP => _Make(Format(COMPARE_REGISTER, d, m)),
                CMN => _Make(Format(COMPARE_NEGATIVE, d, m)),
                ORR => _Make(Logic(Format(BIT_OR, d, m))),
                MUL => _Make(Logic(Format(PRODUCT, d, m))),
                BIC => _Make(Logic(Format(CLEAR_BITS, d, m))),
                _ => _Make(Logic(Format(COMPLEMENT, m))),
            };
        }

        private Lifted _Misc()
        {
            var rm = Source;
            if (Mask(Word, MISC_MASK) == ADJUST_STACK)
            {
                var imm = (uint)Mask(Word, STACK_MASK) * WORD_SIZE;
                return !HasAny(Word, LINK_FLAG) ? _Make(Format(STACK_ADD, Hex(imm))) : _Make(Format(STACK_SUB, Hex(imm)));
            }

            if (Mask(Word, MISC_MASK) == EXTEND)
            {
                return Extract(Word, OFFSET_SHIFT, OP_MASK) switch
                {
                    SXTH => _Make(Format(EXTEND_SIGNED_HALF, Destination, rm)),
                    SXTB => _Make(Format(EXTEND_SIGNED_BYTE, Destination, rm)),
                    UXTH => _Make(Format(EXTEND_HALF, Destination, rm)),
                    _ => _Make(Format(EXTEND_BYTE, Destination, rm)),
                };
            }

            if (Mask(Word, MISC_MASK) == REVERSE)
            {
                return Extract(Word, OFFSET_SHIFT, OP_MASK) switch
                {
                    REV => _Make(Format(REVERSE_WORD, Destination, rm)),
                    REV16 => _Make(Format(REVERSE_HALF, rm, Destination)),
                    REVSH => _Make(Format(REVERSE_SIGNED_HALF, rm, Destination)),
                    _ => _Undefined(BAD_REVERSE),
                };
            }

            if (Mask(Word, PUSH_POP_MASK) == PUSH_POP) return _Stack();

            if (Mask(Word, MISC_MASK) == TRAP) return _Make(Format(BREAKPOINT, Hex(Address)), Flow.Undefined, NO_TARGET, BREAK_NOTE, Lifted.ALWAYS, THUMB_SIZE);

            if (Mask(Word, CPS_MASK) == CPS_OPCODE) return _Make(CPS);

            if (Mask(Word, ENDIAN_MASK) == ENDIAN) return _Undefined(SET_ENDIAN);

            if (Word == NO_OPERATION) return _Make(NOP);

            return _Undefined(BAD_MISC);
        }

        private Lifted _Stack()
        {
            var list = Mask(Word, IMMEDIATE_MASK);
            var extra = HasAny(Word, EXTRA_REGISTER);
            var load = HasAny(Word, LOAD_FLAG);
            var count = System.Numerics.BitOperations.PopCount((uint)list) + (extra ? SET_BIT : CLEAR_BIT);
            var sb = new System.Text.StringBuilder();
            if (!load)
            {
                sb.Append(Format(PUSH_BASE, Hex((uint)count * WORD_SIZE)));
                Registers(list, LOW_REGISTERS).Aggregate(sb, (builder, i) => builder.AppendFormat(STORE_NEXT, i));
                if (extra) sb.Append(PUSH_LINK);
                return _Make(sb.Append(CLOSE_BLOCK).ToString(), Flow.Next, note: Format(PUSH_NOTE, RegList(Combine(list, extra ? LR_MASK : CLEAR_BIT))));
            }

            sb.Append(POP_BASE);
            Registers(list, LOW_REGISTERS).Aggregate(sb, (builder, i) => builder.AppendFormat(READ_NEXT, i));
            if (extra) sb.Append(POP_PC);
            sb.Append(POP_END);
            return _Make(sb.ToString(), extra ? Flow.Return : Flow.Next, note: Format(POP_NOTE, RegList(Combine(list, extra ? PC_MASK : CLEAR_BIT))));
        }
    }
}
