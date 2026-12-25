using Boom.Ctr;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static partial class ShaderTests
{
    private const string COMPUTE_MODULE = "comp.spv";
    private static readonly LcdLayer[] TRANSFER_LAYERS =
    [
        new(false, PLAIN, START_PIXEL, START_PIXEL, TOP_WIDTH, LCD_HEIGHT, START_PIXEL, START_PIXEL, TOP_WIDTH, LCD_HEIGHT),
        new(true, PLAIN, START_PIXEL, START_PIXEL, BOTTOM_WIDTH, LCD_HEIGHT, TOP_WIDTH, START_PIXEL, BOTTOM_WIDTH, LCD_HEIGHT)
    ];

    private static void _CompileTransfer(DirectoryInfo work)
    {
        File.WriteAllText(Path.Combine(work.FullName, LcdTransfer.SOURCE), LcdTransfer.COMPUTE);
        _Run(work, GLSLANG, VULKAN, LcdTransfer.SOURCE);
        _Run(work, VALIDATOR, TARGET, VULKAN_ENV, COMPUTE_MODULE);
    }

    private static void _TransferReadback(DirectoryInfo work, string path)
    {
        _CompileTransfer(work);
        Array.ForEach(new[] { LcdTransfer.CRYSTAL, LcdTransfer.FIRE }, kind =>
        {
            using (var inputs = File.Create(Path.Combine(work.FullName, LcdTransfer.FILE_NAME)))
            using (var lcd = File.Create(Path.Combine(work.FullName, LcdReplay.FILE_NAME)))
                _WriteTransfer(inputs, lcd, kind);
            _Run(work, path, LcdTransfer.MODE);
        });
    }

    private static uint _Pattern(int x, int y, bool touch, bool opaque, bool packed)
    {
        const int range = 256, phase = 113, redStep = 17, greenStep = 29, blueStep = 61;
        const int step5 = 8, step6 = 4, levels5 = 32, levels6 = 64;
        var offset = touch ? phase : START_PIXEL;
        var r = (x * redStep + y + offset) % range;
        var g = (y * greenStep + x + offset) % range;
        var b = ((x + y) * blueStep + offset) % range;
        if (packed)
        {
            r = r / step5 * step5 + r / levels5;
            g = g / step6 * step6 + g / levels6;
            b = b / step5 * step5 + b / levels5;
        }

        var alpha = opaque ? BLACK : (uint)x * range * range * range;
        return alpha + (uint)(r + range * (g + range * b));
    }

    private static uint _LcdPixel(LcdTransfer kind, int x, int y, bool touch) =>
        _Pattern(LCD_HEIGHT - PIXEL - y, kind.Height - PIXEL - x, touch, true, kind.Format == LcdTransfer.RGB565);

    private static void _WriteTransfer(Stream inputs, Stream lcd, LcdTransfer kind)
    {
        byte[] Surface(bool touch) => _Image(kind.Width, kind.Height, (x, y) => _Pattern(x, y, touch, false, false));
        uint Canvas(int x, int row)
        {
            var y = ScreenLayout.CANVAS_HEIGHT - PIXEL - row;
            if (y >= LCD_HEIGHT || x >= TOP_WIDTH + BOTTOM_WIDTH) return BLACK;

            return x < TOP_WIDTH ? _LcdPixel(kind, x, y, false) : _LcdPixel(kind, x - TOP_WIDTH, y, true);
        }

        kind.Write(inputs, Surface(false), Surface(true));
        LcdReplay.Write(lcd, UPRIGHT, TRANSFER_LAYERS,
            _Image(TOP_WIDTH, LCD_HEIGHT, (x, y) => _LcdPixel(kind, x, y, false)),
            _Image(BOTTOM_WIDTH, LCD_HEIGHT, (x, y) => _LcdPixel(kind, x, y, true)),
            _Image(ScreenLayout.CANVAS_WIDTH, ScreenLayout.CANVAS_HEIGHT, Canvas));
    }

    private static bool _Rejected(LcdTransfer kind, byte[] top, byte[] bottom)
    {
        try { kind.Write(Stream.Null, top, bottom); }
        catch (InvalidDataException) { return true; }

        return false;
    }

    internal static void DisplayTransfers()
    {
        const int header = 4 * sizeof(int), screens = 2;
        const uint magic = 0x31524658;
        const uint crystal = 0xFF06226E, fire = 0xFF313031;
        const int padding = (TOP_WIDTH - BOTTOM_WIDTH) * LCD_HEIGHT * CHANNELS;
        const int atlas = 1024, halfAtlas = 512;
        Equal((START_PIXEL, BOTTOM_WIDTH, padding), LcdTransfer.CRYSTAL.SourceWindow(BOTTOM_WIDTH));
        Equal((START_PIXEL, TOP_WIDTH, START_PIXEL), LcdTransfer.CRYSTAL.SourceWindow(TOP_WIDTH));
        Equal((halfAtlas, halfAtlas, START_PIXEL), LcdTransfer.FIRE.SourceWindow(atlas));
        Equal(BLACK, _LcdPixel(LcdTransfer.CRYSTAL, TOP_WIDTH - PIXEL, LCD_HEIGHT - PIXEL, false));
        Equal(crystal, _LcdPixel(LcdTransfer.CRYSTAL, START_PIXEL, START_PIXEL, false));
        Equal(fire, _LcdPixel(LcdTransfer.FIRE, BOTTOM_WIDTH - PIXEL, LCD_HEIGHT - PIXEL, true));
        Array.ForEach(new[] { LcdTransfer.CRYSTAL, LcdTransfer.FIRE }, kind =>
        {
            using var stream = new MemoryStream();
            var pixels = new byte[kind.Width * kind.Height * CHANNELS];
            kind.Write(stream, pixels, pixels);
            Equal(true, _Rejected(kind, pixels, []));
            Equal(true, _Rejected(kind, [], []));
            Equal(true, _Rejected(kind with { Format = PLAIN }, pixels, pixels));
            Equal((long)(header + screens * kind.Width * kind.Height * CHANNELS), stream.Length);
            stream.Position = START_PIXEL;
            using var reader = new BinaryReader(stream);
            Equal(magic, reader.ReadUInt32());
            Equal(kind.Width, reader.ReadInt32());
            Equal(kind.Height, reader.ReadInt32());
            Equal(kind.Format, reader.ReadInt32());
        });
    }
}
