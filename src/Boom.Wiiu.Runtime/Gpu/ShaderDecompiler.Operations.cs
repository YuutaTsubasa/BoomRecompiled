using static BitHelper;
using static System.String;

namespace Boom.Wiiu.Gpu;

internal static partial class ShaderDecompiler
{
    private sealed partial class Translator
    {
        private void _Ternary(AluIns ins, Func<int, string> F, Func<int, string> I,
            out string? fexpr, out string? iexpr)
        {
            fexpr = null;
            iexpr = null;
            switch (ins.Inst)
            {
                case OP3_MAD: fexpr = Format(MAC, F(FIRST_SOURCE), F(SECOND_SOURCE), F(THIRD_SOURCE)); break;
                case OP3_MAD2: fexpr = Format(MAC_DOUBLE, F(FIRST_SOURCE), F(SECOND_SOURCE), F(THIRD_SOURCE)); break;
                case OP3_MAD4: fexpr = Format(MAC_QUAD, F(FIRST_SOURCE), F(SECOND_SOURCE), F(THIRD_SOURCE)); break;
                case OP3_MAD_HALF: fexpr = Format(MAC_HALF, F(FIRST_SOURCE), F(SECOND_SOURCE), F(THIRD_SOURCE)); break;
                case OP3_MAD_IEEE: fexpr = Format(IEEE_MAC, F(FIRST_SOURCE), F(SECOND_SOURCE), F(THIRD_SOURCE)); break;
                case OP3_MAD2_IEEE: fexpr = Format(IEEE_MAC_DOUBLE, F(FIRST_SOURCE), F(SECOND_SOURCE), F(THIRD_SOURCE)); break;
                case OP3_MAD4_IEEE: fexpr = Format(IEEE_MAC_QUAD, F(FIRST_SOURCE), F(SECOND_SOURCE), F(THIRD_SOURCE)); break;
                case OP3_MAD_HALF_IEEE: fexpr = Format(IEEE_MAC_HALF, F(FIRST_SOURCE), F(SECOND_SOURCE), F(THIRD_SOURCE)); break;
                case OP3_CND_EQ: fexpr = Format(CHOOSE_ZERO, F(FIRST_SOURCE), F(SECOND_SOURCE), F(THIRD_SOURCE)); break;
                case OP3_CND_GT: fexpr = Format(CHOOSE_POSITIVE, F(FIRST_SOURCE), F(SECOND_SOURCE), F(THIRD_SOURCE)); break;
                case OP3_CND_GE: fexpr = Format(CHOOSE_NONNEGATIVE, F(FIRST_SOURCE), F(SECOND_SOURCE), F(THIRD_SOURCE)); break;
                case OP3_CND_EQ_INT: iexpr = Format(INTEGER_ZERO_SELECT, I(FIRST_SOURCE), I(SECOND_SOURCE), I(THIRD_SOURCE)); break;
                case OP3_CND_GT_INT: iexpr = Format(INTEGER_POSITIVE_SELECT, I(FIRST_SOURCE), I(SECOND_SOURCE), I(THIRD_SOURCE)); break;
                case OP3_CND_GE_INT: iexpr = Format(INTEGER_NONNEGATIVE_SELECT, I(FIRST_SOURCE), I(SECOND_SOURCE), I(THIRD_SOURCE)); break;
                default: iexpr = _Unsupported(Format(BAD_OP3, ins.Inst)); break;
            }
        }

        private bool _Binary(AluIns ins, Func<int, string> F, Func<int, string> I, Func<int, string> U,
            List<AluIns> group, uint[] literals, Kcache kc, Dictionary<int, string> dot,
            out string? fexpr, out string? iexpr, out string? predCond)
        {
            fexpr = null;
            iexpr = null;
            predCond = null;
            var w1 = ins.W1;
            switch (ins.Inst)
            {
                case OP2_ADD: fexpr = Format(SUM, F(FIRST_SOURCE), F(SECOND_SOURCE)); break;
                case OP2_MUL: fexpr = Format(MULTIPLY, F(FIRST_SOURCE), F(SECOND_SOURCE)); break;
                case OP2_MUL_IEEE: fexpr = Format(IEEE_MULTIPLY, F(FIRST_SOURCE), F(SECOND_SOURCE)); break;
                case OP2_MAX or OP2_MAX_DX10: fexpr = Format(MAXIMUM, F(FIRST_SOURCE), F(SECOND_SOURCE)); break;
                case OP2_MIN or OP2_MIN_DX10: fexpr = Format(MINIMUM, F(FIRST_SOURCE), F(SECOND_SOURCE)); break;
                case OP2_SETE: fexpr = Format(SET_EQUAL, F(FIRST_SOURCE), F(SECOND_SOURCE)); break;
                case OP2_SETGT: fexpr = Format(SET_GREATER, F(FIRST_SOURCE), F(SECOND_SOURCE)); break;
                case OP2_SETGE: fexpr = Format(SET_NOT_LESS, F(FIRST_SOURCE), F(SECOND_SOURCE)); break;
                case OP2_SETNE: fexpr = Format(SET_DIFFERENT, F(FIRST_SOURCE), F(SECOND_SOURCE)); break;
                case OP2_SETE_DX10: iexpr = Format(MASK_EQUAL, F(FIRST_SOURCE), F(SECOND_SOURCE)); break;
                case OP2_SETGT_DX10: iexpr = Format(MASK_GREATER, F(FIRST_SOURCE), F(SECOND_SOURCE)); break;
                case OP2_SETGE_DX10: iexpr = Format(MASK_NOT_LESS, F(FIRST_SOURCE), F(SECOND_SOURCE)); break;
                case OP2_SETNE_DX10: iexpr = Format(MASK_DIFFERENT, F(FIRST_SOURCE), F(SECOND_SOURCE)); break;
                case OP2_FRACT: fexpr = Format(FRACTION, F(FIRST_SOURCE)); break;
                case OP2_TRUNC: fexpr = Format(TRUNCATE, F(FIRST_SOURCE)); break;
                case OP2_CEIL: fexpr = Format(CEILING, F(FIRST_SOURCE)); break;
                case OP2_RNDNE: fexpr = Format(ROUND, F(FIRST_SOURCE)); break;
                case OP2_FLOOR: fexpr = Format(FLOOR, F(FIRST_SOURCE)); break;
                case OP2_MOVA or OP2_MOVA_FLOOR:
                {
                    _usesAr = true;
                    var ch = CHANNEL_NAMES[(int)Extract(w1, DEST_CHANNEL_SHIFT, CHANNEL_MASK)];
                    _Line(Format(MOVE_ADDRESS, ch, F(FIRST_SOURCE)));
                    fexpr = F(FIRST_SOURCE);
                    break;
                }
                case OP2_MOVA_INT:
                {
                    _usesAr = true;
                    var ch = CHANNEL_NAMES[(int)Extract(w1, DEST_CHANNEL_SHIFT, CHANNEL_MASK)];
                    _Line(Format(MOVE_INT_ADDRESS, ch, I(FIRST_SOURCE)));
                    iexpr = I(FIRST_SOURCE);
                    break;
                }
                case OP2_MOV:
                {
                    var hasMods = HasAny(ins.W0, Flag(NEGATE_FIRST)) || HasAny(w1, ABS_FIRST) || HasAny(w1, Flag(CLAMP_BIT)) || Extract(w1, OUTPUT_MODIFIER_SHIFT, CHANNEL_MASK) != 0;
                    if (hasMods) fexpr = F(FIRST_SOURCE); else iexpr = I(FIRST_SOURCE);
                    break;
                }
                case OP2_NOP: return false;
                case OP2_PRED_GT_UINT: predCond = Format(ABOVE, I(FIRST_SOURCE), I(SECOND_SOURCE)); break;
                case OP2_PRED_GE_UINT: predCond = Format(AT_LEAST, I(FIRST_SOURCE), I(SECOND_SOURCE)); break;
                case OP2_PRED_EQ: predCond = Format(EQUAL, F(FIRST_SOURCE), F(SECOND_SOURCE)); break;
                case OP2_PRED_GT: predCond = Format(GREATER, F(FIRST_SOURCE), F(SECOND_SOURCE)); break;
                case OP2_PRED_GE: predCond = Format(NOT_LESS, F(FIRST_SOURCE), F(SECOND_SOURCE)); break;
                case OP2_PRED_NE: predCond = Format(DIFFERENT, F(FIRST_SOURCE), F(SECOND_SOURCE)); break;
                case OP2_KILL_EQ: _Line(Format(KILL_EQUAL, F(FIRST_SOURCE), F(SECOND_SOURCE))); fexpr = FLOAT_ZERO; break;
                case OP2_KILL_GT: _Line(Format(KILL_GREATER, F(FIRST_SOURCE), F(SECOND_SOURCE))); fexpr = FLOAT_ZERO; break;
                case OP2_KILL_GE: _Line(Format(KILL_NOT_LESS, F(FIRST_SOURCE), F(SECOND_SOURCE))); fexpr = FLOAT_ZERO; break;
                case OP2_KILL_NE: _Line(Format(KILL_DIFFERENT, F(FIRST_SOURCE), F(SECOND_SOURCE))); fexpr = FLOAT_ZERO; break;
                case OP2_AND: iexpr = Format(BIT_AND, I(FIRST_SOURCE), I(SECOND_SOURCE)); break;
                case OP2_OR: iexpr = Format(BIT_OR, I(FIRST_SOURCE), I(SECOND_SOURCE)); break;
                case OP2_XOR: iexpr = Format(BIT_XOR, I(FIRST_SOURCE), I(SECOND_SOURCE)); break;
                case OP2_NOT: iexpr = Format(BIT_NOT, I(FIRST_SOURCE)); break;
                case OP2_ADD_INT: iexpr = Format(ADD, I(FIRST_SOURCE), I(SECOND_SOURCE)); break;
                case OP2_SUB_INT: iexpr = Format(SUBTRACT, I(FIRST_SOURCE), I(SECOND_SOURCE)); break;
                case OP2_MAX_INT: iexpr = Format(MAXIMUM, I(FIRST_SOURCE), I(SECOND_SOURCE)); break;
                case OP2_MIN_INT: iexpr = Format(MINIMUM, I(FIRST_SOURCE), I(SECOND_SOURCE)); break;
                case OP2_MAX_UINT: iexpr = Format(UNSIGNED_MAX, U(FIRST_SOURCE), U(SECOND_SOURCE)); break;
                case OP2_MIN_UINT: iexpr = Format(UNSIGNED_MIN, U(FIRST_SOURCE), U(SECOND_SOURCE)); break;
                case OP2_SETE_INT: iexpr = Format(MASK_EQUAL, I(FIRST_SOURCE), I(SECOND_SOURCE)); break;
                case OP2_SETGT_INT: iexpr = Format(MASK_GREATER, I(FIRST_SOURCE), I(SECOND_SOURCE)); break;
                case OP2_SETGE_INT: iexpr = Format(MASK_NOT_LESS, I(FIRST_SOURCE), I(SECOND_SOURCE)); break;
                case OP2_SETNE_INT: iexpr = Format(MASK_DIFFERENT, I(FIRST_SOURCE), I(SECOND_SOURCE)); break;
                case OP2_SETGT_UINT: iexpr = Format(MASK_GREATER, U(FIRST_SOURCE), U(SECOND_SOURCE)); break;
                case OP2_SETGE_UINT: iexpr = Format(MASK_NOT_LESS, U(FIRST_SOURCE), U(SECOND_SOURCE)); break;
                case OP2_KILL_GT_UINT: _Line(Format(KILL_GREATER, U(FIRST_SOURCE), U(SECOND_SOURCE))); iexpr = ZERO_LITERAL; break;
                case OP2_KILL_GE_UINT: _Line(Format(KILL_NOT_LESS, U(FIRST_SOURCE), U(SECOND_SOURCE))); iexpr = ZERO_LITERAL; break;
                case OP2_PRED_EQ_INT: predCond = Format(EQUAL, I(FIRST_SOURCE), I(SECOND_SOURCE)); break;
                case OP2_PRED_GT_INT: predCond = Format(GREATER, I(FIRST_SOURCE), I(SECOND_SOURCE)); break;
                case OP2_PRED_GE_INT: predCond = Format(NOT_LESS, I(FIRST_SOURCE), I(SECOND_SOURCE)); break;
                case OP2_PRED_NE_INT: predCond = Format(DIFFERENT, I(FIRST_SOURCE), I(SECOND_SOURCE)); break;
                case OP2_KILL_EQ_INT: _Line(Format(KILL_EQUAL, I(FIRST_SOURCE), I(SECOND_SOURCE))); iexpr = ZERO_LITERAL; break;
                case OP2_KILL_GT_INT: _Line(Format(KILL_GREATER, I(FIRST_SOURCE), I(SECOND_SOURCE))); iexpr = ZERO_LITERAL; break;
                case OP2_KILL_GE_INT: _Line(Format(KILL_NOT_LESS, I(FIRST_SOURCE), I(SECOND_SOURCE))); iexpr = ZERO_LITERAL; break;
                case OP2_KILL_NE_INT: _Line(Format(KILL_DIFFERENT, I(FIRST_SOURCE), I(SECOND_SOURCE))); iexpr = ZERO_LITERAL; break;
                case OP2_DOT4 or OP2_DOT4_IEEE: fexpr = _Dot(ins, group, literals, kc, dot); break;
                case OP2_CUBE: fexpr = _Cube(ins, group, literals, kc, dot); break;
                case OP2_MAX4: fexpr = _Max(group, literals, kc, dot); break;
                case OP2_EXP: fexpr = Format(EXPONENT, F(FIRST_SOURCE)); break;
                case OP2_LOG_CLAMPED: fexpr = Format(CLAMP_LOG, F(FIRST_SOURCE)); break;
                case OP2_LOG: fexpr = Format(LOGARITHM, F(FIRST_SOURCE)); break;
                case OP2_RECIP_CLAMPED or OP2_RECIP_FF: fexpr = Format(RECIPROCAL, F(FIRST_SOURCE)); break;
                case OP2_RECIP: fexpr = Format(IEEE_RECIPROCAL, F(FIRST_SOURCE)); break;
                case OP2_RSQ_CLAMPED or OP2_RSQ_FF: fexpr = Format(RSQ, F(FIRST_SOURCE)); break;
                case OP2_RSQ: fexpr = Format(IEEE_RSQ, F(FIRST_SOURCE)); break;
                case OP2_SQRT: fexpr = Format(SQRT, F(FIRST_SOURCE)); break;
                case OP2_FLOAT_TO_INT: iexpr = Format(TO_INT, F(FIRST_SOURCE)); break;
                case OP2_INT_TO_FLOAT: fexpr = Format(TO_FLOAT, I(FIRST_SOURCE)); break;
                case OP2_UINT_TO_FLOAT: fexpr = Format(TO_FLOAT, U(FIRST_SOURCE)); break;
                case OP2_SIN: fexpr = Format(SINE, F(FIRST_SOURCE)); break;
                case OP2_COS: fexpr = Format(COSINE, F(FIRST_SOURCE)); break;
                case OP2_ASHR: iexpr = Format(SIGNED_SHIFT, I(FIRST_SOURCE), I(SECOND_SOURCE)); break;
                case OP2_LSHR: iexpr = Format(UNSIGNED_SHIFT, U(FIRST_SOURCE), I(SECOND_SOURCE)); break;
                case OP2_LSHL: iexpr = Format(LEFT_SHIFT, I(FIRST_SOURCE), I(SECOND_SOURCE)); break;
                case OP2_MULLO_INT: iexpr = Format(INTEGER_PRODUCT, I(FIRST_SOURCE), I(SECOND_SOURCE)); break;
                case OP2_MULHI_INT: iexpr = Format(SIGNED_HIGH, I(FIRST_SOURCE), I(SECOND_SOURCE)); break;
                case OP2_MULLO_UINT: iexpr = Format(UNSIGNED_PRODUCT, U(FIRST_SOURCE), U(SECOND_SOURCE)); break;
                case OP2_MULHI_UINT: iexpr = Format(UNSIGNED_HIGH, U(FIRST_SOURCE), U(SECOND_SOURCE)); break;
                case OP2_FLOAT_TO_UINT: iexpr = Format(UNSIGNED_CAST, F(FIRST_SOURCE)); break;
                default: iexpr = _Unsupported(Format(BAD_OP2, ins.Inst)); break;
            }

            return true;
        }
    }
}
