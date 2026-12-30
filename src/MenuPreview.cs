namespace Boom.Launcher;

internal sealed class PhotoFrame
{
    private const int MAX_WIDTH = 8192, MAX_HEIGHT = 4320, MAX_PIXELS = 16_777_216;

    internal static bool Valid(int width, int height) =>
        width is > 0 and <= MAX_WIDTH && height is > 0 and <= MAX_HEIGHT && width * height <= MAX_PIXELS;

    internal int Width { get; }
    internal int Height { get; }
    internal uint[] Pixels { get; }
    internal uint[]? Clean { get; }

    internal PhotoFrame(int width, int height, uint[] pixels, uint[]? clean)
    {
        if (!Valid(width, height)) throw new ArgumentException("Unsupported photo dimensions.");

        if (pixels.Length != width * height) throw new ArgumentException("Photo size mismatch.", nameof(pixels));

        if (clean != null && clean.Length != pixels.Length) throw new ArgumentException("HUD-free size mismatch.", nameof(clean));

        Width = width;
        Height = height;
        Pixels = pixels;
        Clean = clean;
    }
}

internal sealed class MenuPreview
{
    internal const string SETTING = "BOOM_SETTINGS_PREVIEW", VERSION = "1";
    internal const string PHOTO_SETTING = "BOOM_PHOTO_PREVIEW";
    internal PhotoFrame? Photo { get; set; }
    internal bool OpenPhoto { get; set; }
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
