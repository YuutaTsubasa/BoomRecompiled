using static BitHelper;
using static System.String;

namespace Boom.Wiiu.Gpu;

internal static partial class ShaderDecompiler
{
    private sealed partial class Translator
    {
        private string _Dot(AluIns ins, List<AluIns> group, uint[] literals, Kcache kc, Dictionary<int, string> dot)
        {
            if (!dot.TryGetValue(OP2_DOT4, out var d))
            {
                var prefix = ins.Inst == OP2_DOT4 ? MUL_PREFIX : PAREN;
                var separator = ins.Inst == OP2_DOT4 ? SEPARATOR : PRODUCT;
                var terms = group.Where(g => !g.Op3 && g.Inst == ins.Inst && g.Unit < VECTOR_SIZE)
                    .Select(g => Format(DOT_TERM, prefix, _SrcFloat(g, FIRST_SOURCE, literals, kc),
                        separator, _SrcFloat(g, SECOND_SOURCE, literals, kc)));
                _Line(Format(DOT_DECL, string.Join(PLUS, terms)));
                dot[OP2_DOT4] = d = DOT_RESULT;
            }

            return d;
        }

        private string _Cube(AluIns ins, List<AluIns> group, uint[] literals, Kcache kc, Dictionary<int, string> dot)
        {
            if (!dot.ContainsKey(OP2_CUBE))
            {
                var gs = group.Where(g => !g.Op3 && g.Inst == OP2_CUBE && g.Unit < VECTOR_SIZE).OrderBy(g => g.Unit).ToList();
                if (gs.Count == VECTOR_SIZE)
                {
                    string Coordinate(int slot) => _SrcFloat(gs[slot], FIRST_SOURCE, literals, kc);
                    _Line(Format(CUBE_DECL, Coordinate(Z), Coordinate(W), Coordinate(X)));
                    _needCube = true;
                }
                else _unsupported.Add(BAD_CUBE);
                dot[OP2_CUBE] = CUBE_RESULT;
            }

            return Format(CUBE_CHANNEL, CHANNEL_NAMES[Mask(ins.Unit, CHANNEL_MASK)]);
        }

        private string _Max(List<AluIns> group, uint[] literals, Kcache kc, Dictionary<int, string> dot)
        {
            if (!dot.ContainsKey(OP2_MAX4))
            {
                var terms = group.Where(g => !g.Op3 && g.Inst == OP2_MAX4 && g.Unit < VECTOR_SIZE).Select(g => _SrcFloat(g, FIRST_SOURCE, literals, kc)).ToList();
                var e = terms.Aggregate((left, right) => Format(MAXIMUM, left, right));
                _Line(Format(MAX_DECL, e));
                dot[OP2_MAX4] = MAX_RESULT;
            }

            return MAX_RESULT;
        }

        private void _Group(List<AluIns> group, uint[] literals, Kcache kc)
        {
            _Line(OPEN_BLOCK);
            _indent++;
            var results = new string?[UNIT_COUNT];
            var dot = new Dictionary<int, string>();

            group.ForEach(ins => _Evaluate(ins, group, literals, kc, dot, results));
            group.ForEach(ins => _Commit(ins, results));
            Enumerable.Range(0, VECTOR_SIZE).Where(u => results[u] is not null)
                .ToList().ForEach(u => _Line(Format(WRITE_VECTOR, CHANNEL_NAMES[u], results[u])));
            if (results[TRANSCENDENTAL] is not null) _Line(Format(WRITE_SCALAR, results[TRANSCENDENTAL]));
            _indent--;
            _Line(CLOSE_BLOCK);
        }

        private void _Evaluate(AluIns ins, List<AluIns> group, uint[] literals, Kcache kc,
            Dictionary<int, string> dot, string?[] results)
        {
            string F(int s) => _SrcFloat(ins, s, literals, kc);
            string I(int s) => _SrcInt(ins, s, literals, kc);
            string U(int s) => Format(TO_UINT, I(s));
            string? fexpr, iexpr;
            var w1 = ins.W1;
            var updateExec = !ins.Op3 && HasAny(w1, EXEC_UPDATE);
            var updatePred = !ins.Op3 && HasAny(w1, PRED_UPDATE);
            string? predCond = null;
            if (ins.Op3)
                _Ternary(ins, F, I, out fexpr, out iexpr);
            else if (!_Binary(ins, F, I, U, group, literals, kc, dot, out fexpr, out iexpr, out predCond))
                return;

            if (predCond is not null)
            {
                _Line(Format(TEST, ins.Unit, predCond));
                fexpr = Format(PREDICATE, ins.Unit);
                if (updatePred) { _usesPred = true; _Line(Format(WRITE_PRED, ins.Unit)); }

                if (updateExec) _Line(Format(WRITE_EXEC, ins.Unit));
            }

            var expr = fexpr is null ? iexpr! : _FloatResult(ins, fexpr);
            _Line(Format(RESULT_DECL, UNITS[ins.Unit], expr));
            results[ins.Unit] = Format(RESULT, UNITS[ins.Unit]);
        }

        private static string _FloatResult(AluIns ins, string expression)
        {
            var modifier = (int)Extract(ins.W1, OUTPUT_MODIFIER_SHIFT, CHANNEL_MASK);
            if (!ins.Op3 && modifier != 0) expression = Format(SCALE, expression, _Scale(modifier));
            if (HasAny(ins.W1, CLAMP_FLAG)) expression = Format(CLAMP, expression);
            return Format(AS_INT, expression);
        }

        private void _Commit(AluIns ins, string?[] results)
        {
            if (results[ins.Unit] is null) return;

            var w1 = ins.W1;
            var write = ins.Op3 || HasAny(w1, WRITE_FLAG);
            if (!write) return;

            var dst = (int)Extract(w1, ALU_DEST_SHIFT, REG_MASK);
            var dstRel = HasAny(w1, Flag(RELATIVE_DST_BIT));
            var chan = CHANNEL_NAMES[(int)Extract(w1, DEST_CHANNEL_SHIFT, CHANNEL_MASK)];
            var predSel = (int)Extract(ins.W0, PRED_SELECT_SHIFT, CHANNEL_MASK);
            var target = dstRel ? Format(RELATIVE_DST, dst, chan) : Format(REGISTER, dst, chan);
            if (dstRel) _usesAr = true;
            var guard = predSel switch { PRED_TRUE => IF_PRED, PRED_FALSE => IF_NOT_PRED, _ => string.Empty };
            if (predSel >= PRED_TRUE) _usesPred = true;
            _Line(Format(GUARDED_WRITE, guard, target, results[ins.Unit]));
        }
    }
}
