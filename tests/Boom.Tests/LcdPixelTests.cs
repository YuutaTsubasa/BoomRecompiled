using Boom.Ctr;
using Boom.Ctr.Gpu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class LcdPixelTests
{
    private const uint SOURCE = 0x47000000, OUTPUT = 0x47100000, REFERENCE = 0x47200000;
    private const int RGBA_BYTES = sizeof(uint), REGION_BYTES = 0x100000, SEED = 2571, TOP = 400, BOTTOM = 320, HEIGHT = 240;
    private const int PADDED_HEIGHT = 256, PADDED_WIDTH = 512, FIRST = 0;
    private const uint RGBA = 0, BGR = 1, RGB565 = 2, TOP_FLAGS = 0x1000, BOTTOM_FLAGS = 0x1004, PACKED_FLAGS = 0x2004;
    private const uint FLIPPED = 0x1001, LINEAR = 0x1002, SCALED = 0x01001000;
    private const byte SENTINEL = 0xac;

    internal static void Transfers()
    {
        M.Initialize();
        M.Map(SOURCE, REGION_BYTES);
        M.Map(OUTPUT, REGION_BYTES);
        M.Map(REFERENCE, REGION_BYTES);
        var original = new byte[REGION_BYTES];
        new Random(SEED).NextBytes(original);
        original.CopyTo(M.Span(SOURCE, REGION_BYTES));
        _Compare(TOP_FLAGS, HEIGHT, TOP, TOP, BGR);
        _Compare(BOTTOM_FLAGS, HEIGHT, TOP, BOTTOM, BGR);
        _Compare(PACKED_FLAGS, PADDED_HEIGHT, PADDED_WIDTH, TOP, RGB565);
        _Compare(PACKED_FLAGS, PADDED_HEIGHT, PADDED_WIDTH, BOTTOM, RGB565);
        Equal(false, LcdPixels.TryCopy(SOURCE, OUTPUT + REGION_BYTES - 1, HEIGHT, TOP, HEIGHT, TOP, TOP_FLAGS));
        Equal(false, LcdPixels.TryCopy(SOURCE + REGION_BYTES - 1, OUTPUT, HEIGHT, TOP, HEIGHT, TOP, TOP_FLAGS));
        Equal(false, LcdPixels.TryCopy(SOURCE, SOURCE + 1, HEIGHT, TOP, HEIGHT, TOP, TOP_FLAGS));
        Equal(false, LcdPixels.TryCopy(SOURCE, OUTPUT, HEIGHT, BOTTOM, HEIGHT, TOP, TOP_FLAGS));
        Equal(false, LcdPixels.TryCopy(SOURCE, OUTPUT, HEIGHT, TOP, HEIGHT, TOP, FLIPPED));
        Equal(false, LcdPixels.TryCopy(SOURCE, OUTPUT, HEIGHT, TOP, HEIGHT, TOP, LINEAR));
        Equal(false, LcdPixels.TryCopy(SOURCE, OUTPUT, HEIGHT, TOP, HEIGHT, TOP, SCALED));
        Equal(true, M.Span(SOURCE, REGION_BYTES).SequenceEqual(original));
    }

    private static void _Compare(uint flags, uint pitch, uint rows, uint width, uint format)
    {
        M.Span(OUTPUT, REGION_BYTES).Fill(SENTINEL);
        M.Span(REFERENCE, REGION_BYTES).Fill(SENTINEL);
        var bytes = PicaTexture.TransferBytes(format);
        Array.ForEach(Enumerable.Range(FIRST, (int)width * HEIGHT).ToArray(), i =>
        {
            var offset = PicaTexture.TiledOffset(i % HEIGHT, i / HEIGHT, (int)pitch, RGBA_BYTES);
            var c = PicaTexture.ReadPixel(RGBA, SOURCE + offset);
            PicaTexture.WritePixel(format, REFERENCE + (uint)(i * bytes), c.R, c.G, c.B, c.A);
        });

        var enabled = !M.CHECKED && BitConverter.IsLittleEndian;
        Equal(enabled, LcdPixels.TryCopy(SOURCE, OUTPUT, pitch, rows, HEIGHT, width, flags));
        if (!enabled) return;

        Equal(true, M.Span(OUTPUT, REGION_BYTES).SequenceEqual(M.Span(REFERENCE, REGION_BYTES)), flags);
    }
}
