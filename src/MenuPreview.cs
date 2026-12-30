namespace Boom.Launcher;

internal enum CameraMove : byte
{
    None, Left, Right, Lower, Raise, Backward, Forward, TurnLeft, TurnRight, Down, Up, Narrow, Widen, HideNext, HidePrevious, Reset
}

internal enum HiddenHero { None, Sonic, Tails, Knuckles, Amy, Team }

internal readonly record struct CameraPose(int X, int Y, int Z, int Yaw, int Pitch, int Lens, HiddenHero Hidden)
{
    private const int STEP = 1, RANGE = 24, TURN = 36, TILT = 16, LENS = 6;
    internal const float DISTANCE = .25f, DEGREES = 5;

    internal CameraPose Apply(CameraMove move) => move switch
    {
        CameraMove.Left => this with { X = Math.Max(-RANGE, X - STEP) },
        CameraMove.Right => this with { X = Math.Min(RANGE, X + STEP) },
        CameraMove.Lower => this with { Z = Math.Max(-RANGE, Z - STEP) },
        CameraMove.Raise => this with { Z = Math.Min(RANGE, Z + STEP) },
        CameraMove.Backward => this with { Y = Math.Max(-RANGE, Y - STEP) },
        CameraMove.Forward => this with { Y = Math.Min(RANGE, Y + STEP) },
        CameraMove.TurnLeft => this with { Yaw = Math.Max(-TURN, Yaw - STEP) },
        CameraMove.TurnRight => this with { Yaw = Math.Min(TURN, Yaw + STEP) },
        CameraMove.Down => this with { Pitch = Math.Max(-TILT, Pitch - STEP) },
        CameraMove.Up => this with { Pitch = Math.Min(TILT, Pitch + STEP) },
        CameraMove.Narrow => this with { Lens = Math.Max(-LENS, Lens - STEP) },
        CameraMove.Widen => this with { Lens = Math.Min(LENS, Lens + STEP) },
        CameraMove.HideNext => this with { Hidden = Hidden == HiddenHero.Team ? HiddenHero.None : Hidden + STEP },
        CameraMove.HidePrevious => this with { Hidden = Hidden == HiddenHero.None ? HiddenHero.Team : Hidden - STEP },
        CameraMove.Reset => default,
        _ => this
    };
}

internal sealed class PhotoFrame
{
    private const int MAX_WIDTH = 8192, MAX_HEIGHT = 4320, MAX_PIXELS = 16_777_216;

    internal static bool Valid(int width, int height) =>
        width is > 0 and <= MAX_WIDTH && height is > 0 and <= MAX_HEIGHT && width * height <= MAX_PIXELS;

    internal int ViewWidth { get; }
    internal int Width { get; }
    internal int Height { get; }
    internal uint[] Pixels { get; }
    internal uint[]? Clean { get; }

    internal PhotoFrame(int width, int height, uint[] pixels, uint[]? clean, int viewWidth = 0)
    {
        if (!Valid(width, height)) throw new ArgumentException("Unsupported photo dimensions.");

        if (pixels.Length != width * height) throw new ArgumentException("Photo size mismatch.", nameof(pixels));

        if (clean != null && clean.Length != pixels.Length) throw new ArgumentException("HUD-free size mismatch.", nameof(clean));

        ViewWidth = Valid(viewWidth, height) ? viewWidth : width;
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
    internal bool CanMove { get; set; }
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

    internal static MenuPreview? Television(Func<bool, (uint[] Pixels, int W, int H)?> read,
        bool photo = false, uint[]? clean = null, int viewWidth = 0)
    {
        if (read(false) is not { } tv || !_Valid(tv)) return null;

        var pair = new MenuPreview(TV);
        _Resize(tv, pair.Main, TV_WIDTH, TV_HEIGHT);
        if (read(true) is { } pad && _Valid(pad)) _Resize(pad, pair.Pad, PAD_WIDTH, PAD_HEIGHT);
        else if (!photo) return null;

        if (photo && PhotoFrame.Valid(tv.W, tv.H))
            pair.Photo = new(tv.W, tv.H, tv.Pixels, clean?.Length == tv.Pixels.Length ? clean : null, viewWidth);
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
