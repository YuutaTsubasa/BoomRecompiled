using System.Buffers.Binary;

namespace Boom.Titles.Assets;

internal sealed class HandheldFont
{
    private readonly record struct Letter(int Left, int Top, int Width, int Height);
    private readonly record struct Row(int Top, int Height, string Keys);

    private readonly struct GlyphPixels(byte[] source, Letter glyph, byte[] output, int stride, int left) : IPixelVisitor
    {
        public void Visit(int index)
        {
            var x = index % glyph.Width;
            var y = index / glyph.Width;
            var alpha = source[(glyph.Top + y) * SIDE + glyph.Left + x];
            var pixel = ((y * stride) + left + x) * CHANNELS;
            output.AsSpan(pixel, ALPHA).Fill(byte.MaxValue);
            output[pixel + ALPHA] = alpha;
        }
    }

    private const string ATLAS = "/GUI/Fonts/Maps/FontOutline_US_01.tga";
    private const int SIDE = 256, HEADER = 18, FOOTER = 26, CHANNELS = 4, WIDTH = 12, HEIGHT = 14;
    private const int DEPTH = 16, FLAGS = 17, RED = 2, ALPHA = 3, BITS = 32, BOTTOM = 8;
    private const int SIZE = HEADER + SIDE * SIDE * CHANNELS;
    private const int START = 0, MAX_TEXT = 64, TRACKING = 2, WORD_GAP = 6, ROUNDING = 127;
    private const char SPACE = ' ', QUOTE = '"';
    private static readonly byte[] TGA = "\0\0\u0002"u8.ToArray();

    private static readonly Row[] CAPITALS =
    [
        new(81, 19, "123456789ABCD"),
        new(106, 19, "EFGHIJKLMNOPQ"),
        new(131, 19, "RSTUVWXYZbdfh"),
    ];
    private static readonly Row[] HEADINGS =
    [
        new(5, 24, "        ,;     jg"),
        new(31, 24, "pqyacemnorsuvz"),
        new(56, 20, "wx  %@?!#&\\/0"),
        .. CAPITALS,
        new(155, 20, "iklt            "),
        new(180, 20, "       +<>:.   "),
        new(206, 18, "-=~  '*\" ^     "),
    ];

    private readonly byte[] _coverage;
    private readonly Dictionary<char, Letter> _letters;
    private readonly bool _headings;
    private readonly int _height;

    private HandheldFont(byte[] coverage, Dictionary<char, Letter> letters, bool headings, int height)
    {
        _coverage = coverage;
        _letters = letters;
        _headings = headings;
        _height = height;
    }

    internal static HandheldFont? Load(GameDisc disc, bool headings = false)
    {
        var asset = Array.Find(disc.Assets, item => item.Path.Equals(ATLAS, StringComparison.OrdinalIgnoreCase));
        if (asset == null || asset.Bytes is not (SIZE or SIZE + FOOTER)) return null;

        try
        {
            var bytes = new byte[asset.Bytes];
            using var output = new MemoryStream(bytes);
            asset.Copy(output);
            return output.Position == asset.Bytes ? _Decode(bytes, headings) : null;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or OverflowException or NotSupportedException)
        {
            return null;
        }
    }

    private static HandheldFont? _Decode(byte[] bytes, bool headings)
    {
        if (!bytes.AsSpan().StartsWith(TGA) || bytes[DEPTH] != BITS || bytes[FLAGS] != BOTTOM ||
            BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(WIDTH)) != SIDE ||
            BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(HEIGHT)) != SIDE) return null;

        var coverage = new byte[SIDE * SIDE];
        var letters = new Dictionary<char, Letter>();
        var rows = headings ? HEADINGS : CAPITALS;
        var valid = rows.All(row =>
        {
            var glyphs = _ScanRow(bytes, coverage, row);
            if (glyphs.Count != row.Keys.Length) return false;

            Enumerable.Range(START, glyphs.Count).ToList().ForEach(i =>
            {
                var key = row.Keys[i];
                if (key == SPACE) return;

                var glyph = glyphs[i];
                if (key == QUOTE)
                {
                    var secondStroke = glyphs[i + 1];
                    glyph = glyph with { Width = secondStroke.Left + secondStroke.Width - glyph.Left };
                }

                letters.Add(key, glyph);
            });
            return true;
        });
        return valid ? new HandheldFont(coverage, letters, headings, rows.Max(row => row.Height)) : null;
    }

    private static List<Letter> _ScanRow(byte[] bytes, byte[] coverage, Row row)
    {
        var ink = new bool[SIDE + 1];
        Enumerable.Range(row.Top, row.Height).ToList().ForEach(y =>
        {
            var src = HEADER + (SIDE - 1 - y) * SIDE * CHANNELS;
            Enumerable.Range(START, SIDE).ToList().ForEach(x =>
            {
                var pixel = src + x * CHANNELS;
                var amount = (byte)((bytes[pixel + RED] * bytes[pixel + ALPHA] + ROUNDING) / byte.MaxValue);
                coverage[y * SIDE + x] = amount;
                ink[x] = ink[x] || amount != 0;
            });
        });

        var result = new List<Letter>();
        var left = START;
        Enumerable.Range(START, ink.Length).ToList().ForEach(x =>
        {
            if (ink[x]) return;

            if (x > left) result.Add(new(left, row.Top, x - left, row.Height));
            left = x + 1;
        });
        return result;
    }

    internal SurfaceMap? Render(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MAX_TEXT ||
            text.Any(c => c != SPACE && !(_headings ? _letters.ContainsKey(c) : char.IsAsciiLetter(c)))) return null;

        var line = (_headings ? text : text.ToUpperInvariant()).Trim().ToCharArray();
        var width = line.Sum(c => c == SPACE ? WORD_GAP : _letters[c].Width + TRACKING) - TRACKING;
        var output = new byte[width * _height * CHANNELS];
        var left = START;
        Array.ForEach(line, c =>
        {
            if (c == SPACE)
            {
                left += WORD_GAP;
                return;
            }

            var glyph = _letters[c];
            var visitor = new GlyphPixels(_coverage, glyph, output, width, left);
            PixelTraversal.Apply(ref visitor, START, glyph.Width * glyph.Height);
            left += glyph.Width + TRACKING;
        });
        return new(width, _height, output);
    }
}
