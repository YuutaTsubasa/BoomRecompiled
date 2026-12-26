using System.Buffers.Binary;

namespace Boom.Titles.Assets;

internal sealed class HandheldFont
{
    private readonly record struct Letter(int Left, int Top, int Width);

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
    private const int START = 0, ROW_HEIGHT = 25, FIRST_ROW = 3, ROWS = 3, ROW_INSET = 6;
    private const int COLUMNS = 13, DIGITS = 9, LETTERS = 26, MAX_TEXT = 64, TRACKING = 2, WORD_GAP = 6;
    private const int INK_HEIGHT = ROW_HEIGHT - ROW_INSET, ROUNDING = 127;
    private const char SPACE = ' ', FIRST = 'A';
    private static readonly byte[] TGA = "\0\0\u0002"u8.ToArray();

    private readonly byte[] _coverage;
    private readonly Letter[] _letters;

    private HandheldFont(byte[] coverage, Letter[] letters)
    {
        _coverage = coverage;
        _letters = letters;
    }

    internal static HandheldFont? Load(GameDisc disc)
    {
        var asset = Array.Find(disc.Assets, item => item.Path.Equals(ATLAS, StringComparison.OrdinalIgnoreCase));
        if (asset == null || asset.Bytes is not (SIZE or SIZE + FOOTER)) return null;

        try
        {
            var bytes = new byte[asset.Bytes];
            using var output = new MemoryStream(bytes);
            asset.Copy(output);
            return output.Position == asset.Bytes ? _Decode(bytes) : null;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or OverflowException or NotSupportedException)
        {
            return null;
        }
    }

    private static HandheldFont? _Decode(byte[] bytes)
    {
        if (!bytes.AsSpan().StartsWith(TGA) || bytes[DEPTH] != BITS || bytes[FLAGS] != BOTTOM ||
            BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(WIDTH)) != SIDE ||
            BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(HEIGHT)) != SIDE) return null;

        var coverage = new byte[SIDE * SIDE];
        var letters = new List<Letter>();
        var valid = Enumerable.Range(FIRST_ROW, ROWS).All(row =>
        {
            var top = row * ROW_HEIGHT + ROW_INSET;
            var glyphs = _ScanRow(bytes, coverage, top);
            if (glyphs.Count != COLUMNS) return false;

            letters.AddRange(glyphs);
            return true;
        });
        return valid ? new HandheldFont(coverage, letters.Skip(DIGITS).Take(LETTERS).ToArray()) : null;
    }

    private static List<Letter> _ScanRow(byte[] bytes, byte[] coverage, int top)
    {
        var ink = new bool[SIDE + 1];
        Enumerable.Range(top, INK_HEIGHT).ToList().ForEach(y =>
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

            if (x > left) result.Add(new(left, top, x - left));
            left = x + 1;
        });
        return result;
    }

    internal SurfaceMap? Render(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MAX_TEXT ||
            text.Any(c => c != SPACE && !char.IsAsciiLetter(c))) return null;

        var line = text.Trim().ToUpperInvariant().ToCharArray();
        var width = line.Sum(c => c == SPACE ? WORD_GAP : _letters[c - FIRST].Width + TRACKING) - TRACKING;
        var output = new byte[width * INK_HEIGHT * CHANNELS];
        var left = START;
        Array.ForEach(line, c =>
        {
            if (c == SPACE)
            {
                left += WORD_GAP;
                return;
            }

            var glyph = _letters[c - FIRST];
            var visitor = new GlyphPixels(_coverage, glyph, output, width, left);
            PixelTraversal.Apply(ref visitor, START, glyph.Width * INK_HEIGHT);
            left += glyph.Width + TRACKING;
        });
        return new(width, INK_HEIGHT, output);
    }
}
