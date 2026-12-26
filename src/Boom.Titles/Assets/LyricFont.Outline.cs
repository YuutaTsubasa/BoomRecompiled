using System.Numerics;
using Boom.Titles.Collections;

namespace Boom.Titles.Assets;

internal sealed partial class LyricFont
{
    private sealed class Outline(ReadOnlyMemory<byte> data, int origin, Raster raster)
    {
        private const int STYLE_BITS = 4, CONTROL_BITS = 5, MOVE = 1, FILL_LEFT = 2, FILL_RIGHT = 4;
        private const int UNSUPPORTED_STYLE = 24, EDGE_BITS = 4, MIN_EDGE_BITS = 2;
        private const int MAX_EDGES = 512, STEPS = 8, RADIX = 2, FLAG = 1;
        private int _bit, _fillBits;
        private Vector2 _pen = new(origin, ORIGIN);

        internal void Draw()
        {
            _fillBits = _Read(STYLE_BITS);
            if (_Read(STYLE_BITS) != ORIGIN) throw new InvalidDataException(INVALID);

            Sequence.Repeat(MAX_EDGES, () => _Read(FLAG) == ORIGIN ? _Style() : _Edge());
        }

        private int _Read(int width)
        {
            int value = ORIGIN;
            if (width > data.Length * BYTE_BITS - _bit) throw new InvalidDataException(INVALID);

            Sequence.Range(width, _ =>
            {
                int shift = BYTE_BITS - 1 - _bit % BYTE_BITS;
                value = value * RADIX + BitHelper.Extract(data.Span[_bit / BYTE_BITS], shift, FLAG);
                _bit++;
            });
            return value;
        }

        private int _Signed(int bits)
        {
            if (bits == ORIGIN) return ORIGIN;

            var sign = BitHelper.SignedFlag(bits - 1);
            var value = _Read(bits);
            return value >= sign ? value - sign - sign : value;
        }

        private bool _Style()
        {
            var flags = _Read(CONTROL_BITS);
            if (BitHelper.HasAny(flags, UNSUPPORTED_STYLE)) throw new InvalidDataException(INVALID);

            if (BitHelper.HasAny(flags, MOVE))
            {
                var bits = _Read(CONTROL_BITS);
                _pen = new(origin + _Signed(bits), _Signed(bits));
            }

            if (BitHelper.HasAny(flags, FILL_LEFT)) _Read(_fillBits);
            if (BitHelper.HasAny(flags, FILL_RIGHT)) _Read(_fillBits);
            return flags != END;
        }

        private bool _Edge()
        {
            var straight = _Read(FLAG) != ORIGIN;
            var bits = MIN_EDGE_BITS + _Read(EDGE_BITS);
            if (!straight)
            {
                var control = _pen + new Vector2(_Signed(bits), _Signed(bits));
                var end = control + new Vector2(_Signed(bits), _Signed(bits));
                _Curve(control, end);
                return true;
            }

            var both = _Read(FLAG) != ORIGIN;
            var vertical = !both && _Read(FLAG) != ORIGIN;
            var x = vertical ? ORIGIN : _Signed(bits);
            var y = both || vertical ? _Signed(bits) : ORIGIN;
            _Line(_pen + new Vector2(x, y));
            return true;
        }

        private void _Curve(Vector2 control, Vector2 end)
        {
            var start = _pen;
            Sequence.Range(STEPS, i =>
            {
                float t = (i + 1) / (float)STEPS;
                _Line(Vector2.Lerp(Vector2.Lerp(start, control, t), Vector2.Lerp(control, end, t), t));
            });
        }

        private void _Line(Vector2 end)
        {
            raster.Add(_pen, end);
            _pen = end;
        }
    }
}
