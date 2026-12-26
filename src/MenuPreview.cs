namespace Boom.Launcher;

internal sealed class MenuPreview
{
    internal const string SETTING = "BOOM_SETTINGS_PREVIEW", VERSION = "1";
    internal const byte HANDHELD = 1, TV = 2;
    private const int TOP_WIDTH = 400, LOWER_WIDTH = 320, LCD_HEIGHT = 240;
    private const int TV_WIDTH = 384, TV_HEIGHT = 216, PAD_WIDTH = 256, PAD_HEIGHT = 144;
    internal byte Format { get; }
    internal uint[] Main { get; }
    internal uint[] Pad { get; }
    internal int MainWidth => Format == TV ? TV_WIDTH : TOP_WIDTH;
    internal int PadWidth => Format == TV ? PAD_WIDTH : LOWER_WIDTH;

    internal MenuPreview(byte format)
    {
        Format = format;
        if (format is not (HANDHELD or TV)) throw new IOException("Unknown menu preview format.");

        Main = new uint[MainWidth * (format == TV ? TV_HEIGHT : LCD_HEIGHT)];
        Pad = new uint[PadWidth * (format == TV ? PAD_HEIGHT : LCD_HEIGHT)];
    }

    internal static MenuPreview Handheld(uint[] top, uint[] bottom)
    {
        var pair = new MenuPreview(HANDHELD);
        top.AsSpan().CopyTo(pair.Main);
        bottom.AsSpan().CopyTo(pair.Pad);
        return pair;
    }

    internal static MenuPreview? Television(Func<bool, (uint[] Pixels, int W, int H)?> read)
    {
        if (read(false) is not { } tv || !_Valid(tv) || read(true) is not { } pad || !_Valid(pad)) return null;

        var pair = new MenuPreview(TV);
        _Resize(tv, pair.Main, TV_WIDTH, TV_HEIGHT);
        _Resize(pad, pair.Pad, PAD_WIDTH, PAD_HEIGHT);
        return pair;
    }

    private static bool _Valid((uint[] Pixels, int W, int H) frame) =>
        frame.W > 0 && frame.H > 0 && (long)frame.W * frame.H == frame.Pixels.Length;

    private static void _Resize((uint[] Pixels, int W, int H) source, uint[] target, int width, int height)
    {
        const int halves = 2, first = 0;
        var columns = Enumerable.Range(first, width).Select(x => (x * source.W + source.W / halves) / width).ToArray();
        Enumerable.Range(first, height).ToList().ForEach(y =>
        {
            int row = ((y * source.H + source.H / halves) / height) * source.W;
            int offset = y * width;
            Array.ForEach(columns, x => target[offset++] = source.Pixels[row + x]);
        });
    }
}
