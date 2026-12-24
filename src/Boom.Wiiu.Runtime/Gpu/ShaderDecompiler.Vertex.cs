using static BitHelper;
using static System.String;

namespace Boom.Wiiu.Gpu;

internal static partial class ShaderDecompiler
{
    private sealed partial class Translator
    {
        private readonly HashSet<int> _vertexBuffers = new();

        private void _FetchAttributes()
        {
            var count = (int)Math.Min(MAX_SEMANTICS, pair.VsRegs[SEMANTIC_COUNT]);
            Array.ForEach(pair.Attribs, a =>
            {
                var match = Enumerable.Range(0, count)
                    .FirstOrDefault(k => Mask(pair.VsRegs[FIRST_SEMANTIC + k], BYTE_MASK) == a.Location, NO_MATCH);
                if (match >= 0) _Attribute(a, match + 1);
            });
        }

        private void _Attribute(Attrib a, int gpr)
        {
            _vertexBuffers.Add((int)a.Buffer);
            const int perInstance = 1;
            var instance = a.Divisor > perInstance ? Format(INSTANCE_DIVISOR, a.Divisor) : INSTANCE_ID;
            var index = a.Type == INSTANCE_TYPE ? instance : VERTEX_ID;
            _Line(Format(ATTRIBUTE_ADDRESS, index, a.Buffer, a.Offset, a.Buffer));
            _Line(Format(ATTRIBUTE_VALUE, _FetchExpr(a)));
            var one = HasAny(a.Format, ATTR_INTEGER) ? INTEGER_ONE : FLOAT_ONE_BITS;
            Array.ForEach(CHANNELS, i =>
            {
                var selection = (int)Extract(a.Mask, HIGH_BYTE - BYTE_BITS * i, BYTE_MASK);
                var value = selection switch
                {
                    < VECTOR_SIZE => Format(SWIZZLE, CHANNEL_NAMES[selection]),
                    SELECT_ZERO => ZERO_LITERAL,
                    SELECT_ONE => one,
                    _ => null
                };
                if (value is not null) _Line(Format(ATTRIBUTE_WRITE, gpr, CHANNEL_NAMES[i], value));
            });

            _Line(CLOSE_BLOCK);
        }

        private static readonly Dictionary<uint, (int Bits, int Count, bool Float)> SHAPES = new()
        {
            [0x00] = (8, 1, false), [0x02] = (16, 1, false), [0x03] = (16, 1, true), [0x04] = (8, 2, false),
            [0x05] = (32, 1, false), [0x06] = (32, 1, true), [0x07] = (16, 2, false), [0x08] = (16, 2, true),
            [0x0A] = (8, 4, false), [0x0C] = (32, 2, false), [0x0D] = (32, 2, true), [0x0E] = (16, 4, false),
            [0x0F] = (16, 4, true), [0x10] = (32, 3, false), [0x11] = (32, 3, true), [0x12] = (32, 4, false),
            [0x13] = (32, 4, true)
        };

        private string _FetchExpr(Attrib a)
        {
            var type = Mask(a.Format, BYTE_MASK);
            var integer = HasAny(a.Format, ATTR_INTEGER);
            var signed = HasAny(a.Format, ATTR_SIGNED);
            var scaled = HasAny(a.Format, ATTR_SCALED);
            var b = a.Buffer;
            if (!SHAPES.TryGetValue(type, out var shape))
            {
                _unsupported.Add(Format(BAD_FORMAT, a.Format));
                return DEFAULT_ATTRIBUTE;
            }

            var swap = a.Endian == DEFAULT_ENDIAN ? _SwapMode(shape.Bits) : (int)a.Endian;
            string Component(int i)
            {
                if (i >= shape.Count) return _DefaultComponent(i, integer);

                var bitPos = i * shape.Bits;
                var raw = _ReadAttribute(b, swap, bitPos, shape.Bits);
                return _Convert(raw, shape.Bits, shape.Float, integer, signed, scaled);
            }

            return Format(INT_VECTOR, string.Join(SEPARATOR, CHANNELS.Select(Component)));
        }

        private static int _SwapMode(int bits) => bits switch
        {
            BYTE_BITS => NO_SWAP,
            HALF_BITS => HALF_SWAP,
            _ => WORD_SWAP
        };

        private static string _DefaultComponent(int channel, bool integer)
        {
            if (channel != W) return ZERO_LITERAL;

            return integer ? INTEGER_ONE : FLOAT_ONE_BITS;
        }

        private static string _ReadAttribute(uint buffer, int swap, int bitPos, int bits)
        {
            var read = swap switch
            {
                HALF_SWAP => SWAP_HALF,
                WORD_SWAP => SWAP_WORD,
                _ => READ_VERTEX
            };
            var word = Format(read, buffer, WORD_BYTES * (bitPos / WORD_BITS));
            return bits == WORD_BITS ? word : Format(MASK_COMPONENT, word, bitPos % WORD_BITS, Flag(bits) - 1);
        }

        private static string _Convert(string raw, int bits, bool floating, bool integer, bool signed, bool scaled)
        {
            if (floating) return Format(bits == WORD_BITS ? TO_INT : UNPACK_HALF, raw);

            var max = SignedFlag64(bits) - 1;
            var sx = bits == WORD_BITS ? Format(TO_INT, raw) : Format(SIGN_EXTEND, raw, WORD_BITS - bits, WORD_BITS - bits);
            if (integer) return signed ? sx : Format(TO_INT, raw);

            if (scaled) return Format(FLOAT_BITS, signed ? sx : raw);

            if (signed) return Format(NORMALIZE_SIGNED, sx, ShiftRight(max, SIGN_SHIFT));

            return Format(NORMALIZE_UNSIGNED, raw, max);
        }

        private void _Export(uint w0, uint w1)
        {
            var arrayBase = (int)Mask(w0, EXPORT_MASK);
            var type = (int)Extract(w0, EXPORT_TYPE_SHIFT, CHANNEL_MASK);
            var gpr = (int)Extract(w0, EXPORT_REG_SHIFT, REG_MASK);
            var rel = HasAny(w0, Flag(RELATIVE_EXPORT_BIT));
            var burst = (int)Extract(w1, EXPORT_BURST_SHIFT, NIBBLE_MASK) + 1;
            var sel = new[] { (int)Mask(w1, SELECTOR_MASK), (int)Extract(w1, EXPORT_Y_SHIFT, SELECTOR_MASK), (int)Extract(w1, EXPORT_Z_SHIFT, SELECTOR_MASK), (int)Extract(w1, EXPORT_W_SHIFT, SELECTOR_MASK) };
            if (rel) _unsupported.Add(RELATIVE_EXPORT);
            Enumerable.Range(0, burst).ToList().ForEach(k =>
            {
                var r = gpr + k;
                string Comp(int i) => sel[i] switch { < VECTOR_SIZE => Format(EXPORT_COMPONENT, r, CHANNEL_NAMES[sel[i]]), SELECT_ZERO => FLOAT_ZERO, SELECT_ONE => FLOAT_ONE, _ => FLOAT_ZERO };
                var v = Format(VECTOR, Comp(X), Comp(Y), Comp(Z), Comp(W));
                var target = arrayBase + k;
                if (isVertex) _VertexExport(type, target, v, Comp, sel);
                else if (type == 0) _PixelExport(target, v, Comp);
            });
        }

        private void _VertexExport(int type, int target, string v, Func<int, string> component, int[] sel)
        {
            if (type == POSITION_EXPORT)
            {
                if (target == POSITION_SLOT) _Line(Format(POSITION, v));
                else if (target == POINT_SLOT && sel[0] < VECTOR_SIZE) _Line(Format(POINT_SIZE, component(X)));
                return;
            }

            if (type != PARAM_EXPORT || !paramToPsInput.TryGetValue(target, out var loc)) return;

            _Line(Format(VARYING, loc, v));
        }

        private void _PixelExport(int target, string v, Func<int, string> component)
        {
            if (target < COLOR_COUNT)
            {
                _colorOutputs.Add(target);
                _Line(target == 0 ? Format(ALPHA_TEST, v) : Format(COLOR, target, v));
                return;
            }

            if (target != DEPTH_SLOT) return;

            _Line(Format(DEPTH, component(X)));
        }
    }
}
