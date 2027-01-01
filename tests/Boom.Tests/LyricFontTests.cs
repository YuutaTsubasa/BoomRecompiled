extern alias TitleLibrary;
using System.IO.Compression;
using TitleLibrary::Boom.Titles.Assets;

namespace Boom.Tests;

internal static class LyricFontTests
{
    private const ushort TAG = 75 * 64 + 63, ID = 1, COUNT = 1, CODE = 'A';
    private const byte VERSION = 10, FLAGS = 140, ENGLISH = 1;
    private const int METRICS = 6, FRAME = 5, HEADER = 8, FIRST_OFFSET = 8;
    private const int SIDE = 32, TRACKING = 2, GAP = SIDE * 4 + 3;
    private const int TAG_HEADER = sizeof(ushort) + sizeof(int);
    private static readonly byte[] ARCH = [16, 12, 38, 210, 128, 10, 0, 10, 0, 88, 0, 244, 176, 0, 0];
    private const short ADVANCE = 10240;
    private const string LETTER = "A", PAIR = "AA", UNKNOWN = "B";
    private static readonly byte[] SIGNATURE = "CFX"u8.ToArray();
    private static readonly byte[] FACE = "IwataKabelHybrid\0"u8.ToArray();
    private static readonly byte[] SQUARE = [16, 12, 39, 209, 64, 7, 170, 128, 15, 75, 0, 30, 182, 0, 0];

    internal static void Headings()
    {
        var font = LyricFont.Read(() => _Movie(SQUARE)) ?? throw new InvalidOperationException();
        var square = font.Render(LETTER) ?? throw new InvalidOperationException();
        Check.Equal(SIDE, square.Width);
        Check.Equal(SIDE, square.Height);
        Check.Equal(true, square.Rgba.All(value => value == byte.MaxValue));
        var pair = font.Render(PAIR) ?? throw new InvalidOperationException();
        Check.Equal(SIDE + SIDE + TRACKING, pair.Width);
        Check.Equal(byte.MinValue, pair.Rgba[GAP]);
        var arch = LyricFont.Read(() => _Movie(ARCH))?.Render(LETTER) ?? throw new InvalidOperationException();
        Check.Equal(true, arch.Rgba.Any(value => value is > byte.MinValue and < byte.MaxValue));
        Check.Equal(true, font.Render(UNKNOWN) is null);
        const int limit = TitleLibrary::Boom.Titles.TitleScene.LyricHeadings.MAX_LETTERS;
        var longest = new string((char)CODE, limit);
        Check.Equal(true, font.Render(longest) != null);
        Check.Equal(true, font.Render(longest + LETTER) is null);
        var compact = font.Render(longest + longest, compact: true) ?? throw new InvalidOperationException();
        Check.Equal(SIDE, compact.Height + compact.Height);
        Check.Equal(true, font.Render(longest + longest + LETTER, compact: true) is null);
        Check.Equal(true, LyricFont.Read(() => null) is null);
        Check.Equal(true, LyricFont.Read(() => _Movie(SQUARE, int.MaxValue)) is null);
        Check.Equal(true, LyricFont.Read(() => _Movie([]))?.Render(LETTER) is null);
    }

    private static byte[] _Movie(byte[] shape, int offset = FIRST_OFFSET)
    {
        using var tag = new MemoryStream();
        using var data = new BinaryWriter(tag);
        data.Write(ID);
        data.Write(FLAGS);
        data.Write(ENGLISH);
        data.Write((byte)FACE.Length);
        data.Write(FACE);
        data.Write(COUNT);
        data.Write(offset);
        data.Write(FIRST_OFFSET + shape.Length);
        data.Write(shape);
        data.Write(CODE);
        data.Write(new byte[METRICS]);
        data.Write(ADVANCE);
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        writer.Write(SIGNATURE);
        writer.Write(VERSION);
        writer.Write(HEADER + FRAME + TAG_HEADER + (int)tag.Length);
        using (var body = new BinaryWriter(new ZLibStream(output, CompressionLevel.Fastest, true)))
        {
            body.Write(new byte[FRAME]);
            body.Write(TAG);
            body.Write((int)tag.Length);
            body.Write(tag.ToArray());
        }

        return output.ToArray();
    }
}
