using System.Numerics;
using Boom.Titles.Collections;

namespace Boom.Titles.Assets;

internal sealed partial class LyricFont
{
    private sealed class Raster(bool compact)
    {
        private const int SAMPLES = 4, PIXELS_PER_EM = 64, EM = 20480;
        private const float SCALE = SAMPLES * PIXELS_PER_EM / (float)EM, CENTER = .5f;
        private const int WIDTH = 2048, HEIGHT = 192, LEFT = -PIXELS_PER_EM, TOP = -2 * PIXELS_PER_EM;
        private const int RGBA = 4, ALPHA = 3, PAIR = 2, MAX_HITS = 262144;
        private readonly float _scale = compact ? SCALE / PAIR : SCALE;
        private readonly List<float>?[] _rows = new List<float>[HEIGHT * SAMPLES];
        private int _left = WIDTH, _top = HEIGHT, _right, _bottom, _hits;

        internal void Add(Vector2 from, Vector2 to)
        {
            if (from.Y == to.Y) return;

            var offset = new Vector2(LEFT, TOP) * SAMPLES;
            var a = from * _scale - offset;
            var b = to * _scale - offset;
            if (a.Y > b.Y) (a, b) = (b, a);
            if (a.Y < ORIGIN || b.Y > _rows.Length || Math.Min(a.X, b.X) < ORIGIN || Math.Max(a.X, b.X) > WIDTH * SAMPLES)
                throw new InvalidDataException(INVALID);

            int first = _Index(a.Y), stop = _Index(b.Y);
            _hits += stop - first;
            if (_hits > MAX_HITS) throw new InvalidDataException(INVALID);

            Sequence.Range(stop - first, i =>
            {
                int y = first + i;
                var t = (y + CENTER - a.Y) / (b.Y - a.Y);
                (_rows[y] ??= []).Add(float.Lerp(a.X, b.X, t));
            });
        }

        private static int _Index(float coordinate) => (int)MathF.Ceiling(coordinate - CENTER);

        internal SurfaceMap? Render()
        {
            var coverage = new byte[WIDTH * HEIGHT];
            Sequence.Range(_rows.Length, y =>
            {
                if (_rows[y] is not { } row) return;

                if (row.Count % PAIR != ORIGIN) throw new InvalidDataException(INVALID);

                row.Sort();
                Sequence.Range(row.Count / PAIR, i => _Span(coverage, y / SAMPLES, _Index(row[i * PAIR]), _Index(row[i * PAIR + 1])));
            });
            if (_right <= _left) return null;

            var width = _right - _left;
            var height = _bottom - _top;
            var result = new byte[width * height * RGBA];
            Array.Fill(result, byte.MaxValue);
            Sequence.Range(width * height, i =>
            {
                var alpha = coverage[(_top + i / width) * WIDTH + _left + i % width];
                result[i * RGBA + ALPHA] = (byte)(alpha * byte.MaxValue / (SAMPLES * SAMPLES));
            });
            return new(width, height, result);
        }

        private void _Span(byte[] coverage, int y, int first, int stop)
        {
            if (first >= stop) return;

            _left = Math.Min(_left, first / SAMPLES);
            _right = Math.Max(_right, (stop - 1) / SAMPLES + 1);
            _top = Math.Min(_top, y);
            _bottom = Math.Max(_bottom, y + 1);
            Sequence.Range(stop - first, i => coverage[y * WIDTH + (i + first) / SAMPLES]++);
        }
    }

    internal const int MAX_LETTERS = 32;
    private const int TRACKING = 640;

    internal SurfaceMap? Render(string text, bool compact = false)
    {
        const int compactLimit = MAX_LETTERS * 2;
        if (text.Length == ORIGIN || text.Length > (compact ? compactLimit : MAX_LETTERS)) return null;

        try
        {
            var raster = new Raster(compact);
            var origin = ORIGIN;
            if (!text.All(_letters.ContainsKey)) return null;

            Sequence.Range(text.Length, i =>
            {
                var c = text[i];
                var letter = _letters[c];

                if (c != FIRST) new Outline(letter.Shape, origin, raster).Draw();
                origin += letter.Advance + TRACKING;
            });
            return raster.Render();
        }
        catch (InvalidDataException) { return null; }
    }
}
