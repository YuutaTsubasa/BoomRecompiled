using static BitHelper;
using static System.String;

namespace Boom.Wiiu.Gpu;

internal static partial class ShaderDecompiler
{
    private sealed partial class Translator
    {
        private static readonly HashSet<int> TRANS_ONLY = [0x61, 0x62, 0x63, 0x64, 0x65, 0x66, 0x67, 0x68, 0x69, 0x6A, 0x6C, 0x6D, 0x6E, 0x6F, 0x73, 0x74, 0x75, 0x76, 0x77, 0x78, 0x79];

        private void _Alu(uint addr, uint count, Kcache kc)
        {
            _Line(ACTIVE_BLOCK);
            _indent++;
            _Line(NEXT_MASK);
            var slot = (int)addr;
            var end = (int)(addr + count);
            var group = new List<AluIns>();
            var literals = new uint[VECTOR_SIZE];
            bool Finished(int _)
            {
                if (slot >= end) return true;

                group.Clear();
                slot = _ReadGroup(slot, group, literals);
                _Group(group, literals, kc);
                return false;
            }

            Enumerable.Range(0, (int)count).Any(Finished);
            _Line(APPLY_MASK);
            _indent--;
            _Line(CLOSE_BLOCK);
        }

        private int _ReadGroup(int slot, List<AluIns> group, uint[] literals)
        {
            var used = new bool[UNIT_COUNT];
            var literalCount = NO_LITERALS;
            bool Last(int index)
            {
                var w0 = code[SLOT_WORDS * index];
                var w1 = code[SLOT_WORDS * index + 1];
                var op3 = Extract(w1, OP3_FLAG_SHIFT, SELECTOR_MASK) != 0;
                var inst = op3 ? (int)Extract(w1, OP3_INST_SHIFT, COMPACT_MASK) : (int)Extract(w1, OP2_INST_SHIFT, OP2_MASK);
                var chan = (int)Extract(w1, DEST_CHANNEL_SHIFT, CHANNEL_MASK);
                var unit = used[chan] || !op3 && TRANS_ONLY.Contains(inst) ? TRANSCENDENTAL : chan;
                used[unit] = true;
                group.Add(new AluIns { W0 = w0, W1 = w1, Op3 = op3, Inst = inst, Unit = unit });
                literalCount = Math.Max(literalCount, _LiteralCount(w0, w1, op3));
                return HasAny(w0, LAST_IN_GROUP);
            }

            var next = Enumerable.InfiniteSequence(slot, SLOT_STEP).First(Last) + 1;
            Array.Copy(code, SLOT_WORDS * next, literals, FIRST_SOURCE, literalCount);
            return next + (literalCount + 1) / SLOT_WORDS;
        }

        private static int _LiteralCount(uint w0, uint w1, bool op3) =>
            Enumerable.Range(0, op3 ? TERNARY : BINARY)
                .Select(s => _SrcSelChan(w0, w1, s))
                .Where(src => src.Sel == LITERAL_SOURCE)
                .Select(src => src.Chan + 1)
                .DefaultIfEmpty(NO_LITERALS).Max();

        private static (int Sel, int Chan) _SrcSelChan(uint w0, uint w1, int s) => s switch
        {
            0 => ((int)Mask(w0, SOURCE_MASK), (int)Extract(w0, SRC_FIRST_CHANNEL_SHIFT, CHANNEL_MASK)),
            SECOND_SOURCE => ((int)Extract(w0, SRC_SECOND_SELECTOR_SHIFT, SOURCE_MASK), (int)Extract(w0, SRC_SECOND_CHANNEL_SHIFT, CHANNEL_MASK)),
            _ => ((int)Mask(w1, SOURCE_MASK), (int)Extract(w1, SRC_LAST_CHANNEL_SHIFT, CHANNEL_MASK)),
        };

        private string _SrcInt(AluIns ins, int s, uint[] literals, Kcache kc)
        {
            var (sel, chan) = _SrcSelChan(ins.W0, ins.W1, s);
            var rel = s switch { 0 => Extract(ins.W0, SRC_FIRST_REL_SHIFT, BIT_MASK), SECOND_SOURCE => Extract(ins.W0, SRC_SECOND_REL_SHIFT, BIT_MASK), _ => Extract(ins.W1, SRC_LAST_REL_SHIFT, BIT_MASK) } != 0;
            var indexMode = (int)Extract(ins.W0, INDEX_MODE_SHIFT, SELECTOR_MASK);
            var c = CHANNEL_NAMES[chan];
            string RelIndex() { _usesAr = true; return indexMode switch { < VECTOR_SIZE => Format(ADDRESS_REGISTER, CHANNEL_NAMES[indexMode]), _ => LOOP_REGISTER }; }

            if (sel < UNIFORM_START) return rel ? Format(RELATIVE_REG, sel, RelIndex(), c) : Format(REGISTER, sel, c);

            if (sel < UNIFORM_END) return _Uniform(sel, c, rel, kc, RelIndex);

            if (sel >= REG_START)
            {
                _usesRegs = true;
                var name = isVertex ? VERTEX_REGS : PIXEL_REGS;
                return rel ? Format(RELATIVE_UNIFORM, name, sel - REG_START, RelIndex(), c) : Format(UNIFORM, name, sel - REG_START, c);
            }

            return sel switch
            {
                ZERO_SOURCE => ZERO_LITERAL,
                FLOAT_SOURCE => FLOAT_ONE_BITS,
                INT_SOURCE => INTEGER_ONE,
                NEGATIVE_SOURCE => INTEGER_NEGATIVE,
                HALF_SOURCE => FLOAT_HALF_BITS,
                LITERAL_SOURCE => Format(LITERAL, literals[chan]),
                VECTOR_SOURCE => Format(PREVIOUS_VECTOR, c),
                SCALAR_SOURCE => PREVIOUS_SCALAR,
                _ => _Unsupported(Format(BAD_SOURCE, sel)),
            };
        }

        private string _Uniform(int sel, char channel, bool relative, Kcache kc, Func<string> index)
        {
            var second = sel >= NEXT_UNIFORM;
            var bank = second ? kc.Bank1 : kc.Bank0;
            var address = second ? kc.Addr1 : kc.Addr0;
            var start = second ? NEXT_UNIFORM : UNIFORM_START;
            var offset = address * UNIFORM_STRIDE + (sel - start);
            _uniformBanks.Add(bank);
            var name = Format(INDEXED_NAME, isVertex ? VERTEX_UNIFORM : PIXEL_UNIFORM, bank);
            return relative ? Format(RELATIVE_UNIFORM, name, offset, index(), channel) : Format(UNIFORM, name, offset, channel);
        }

        private string _Unsupported(string what)
        {
            _unsupported.Add(what);
            return ZERO_LITERAL;
        }

        private string _SrcFloat(AluIns ins, int s, uint[] literals, Kcache kc)
        {
            var raw = _SrcInt(ins, s, literals, kc);
            var f = raw switch
            {
                ZERO_LITERAL => FLOAT_ZERO,
                FLOAT_ONE_BITS => FLOAT_ONE,
                FLOAT_HALF_BITS => FLOAT_HALF,
                _ => Format(AS_FLOAT, raw),
            };
            bool neg, abs;
            if (s == 0) { neg = HasAny(ins.W0, Flag(NEGATE_FIRST)); abs = !ins.Op3 && HasAny(ins.W1, ABS_FIRST); }
            else if (s == SECOND_SOURCE) { neg = HasAny(ins.W0, Flag(NEGATE_SECOND)); abs = !ins.Op3 && HasAny(ins.W1, ABS_SECOND); }
            else { neg = HasAny(ins.W1, Flag(NEGATE_FIRST)); abs = false; }

            if (abs) f = Format(ABSOLUTE, f);
            if (neg) f = Format(NEGATE, f);
            return f;
        }
    }
}
