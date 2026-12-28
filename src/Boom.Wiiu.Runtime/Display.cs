using static BitHelper;
using SDL;
using Boom.Wiiu.Gpu;
using static SDL.SDL3;

namespace Boom.Wiiu;

internal static unsafe partial class Display
{
    private const string TITLE_LOG = "[menu] title at {0}";
    private const string FILE_LOG = "[menu] file select at {0}";
    private const string TEAL_LOG = "[teal] {0} {1}";
    private const string CALL_PATH = "calls_{0}-{1}.txt";
    private const string DISPATCH_PATH = "dispatch_{0}-{1}.txt";
    private const string DISPATCH_ENTRY = "{0:X8} {1}";
    private const string DISPATCH_LOG = "[display] wrote dispatch_{0}-{1}.txt ({2} targets)";
    private const string SCREENSHOT_NAME = "{0}_{1:D5}";
    private const string SAVED_LOG = "[display] saved frame {0} to {1}";
    private const string INIT_ERROR = "[display] SDL_Init failed: {0}; running without a window";
    private const string CONTEXT_ERROR = "[display] no OpenGL 4.5 context: {0}";

    private const int FRAME_PENDING = 1, NORMAL_ADVANCE = 2, BOOT_FRAMES = 12, CONFIRM = 62;
    private const int FAST_CONFIRM = 10, NO_INPUT = 0, PRESS = 8, FAST_PRESS = 3, PARK = 132;
    private const int FAST_PARK = 26, TITLE_PULSE = 6, TITLE_PERIOD = 18, TITLE_READY = 144;
    private const int FAST_PULSE = 2, FAST_PERIOD = 4, FAST_TITLE = 12, HALF_HEIGHT = 360;
    private const int HALF_WIDTH = 640, SIDE_Y = 180, INSET_HEIGHT = 225, INSET_WIDTH = 400;
    private const int INSET_Y = 471, INSET_X = 856;
    private const int PIXEL_STRIDE = 4, CHANNEL_MASK = 0xFF, RED_SHIFT = 16, GREEN_SHIFT = 8;
    private const int DELTA_MAX = 45, DELTA_MIN = 15, BLUE_MAX = 180, BLUE_MIN = 115, GREEN_MAX = 205;
    private const int GREEN_MIN = 140, RED_MAX = 30, FAST_PREVIEW = 11, BUTTON_MASK = 0x00FFFFFF;
    private const int STICK_MASK = 0x0F000000, FULL_AXIS = 1, PIXEL_BYTES = 4, HEADER_BYTES = 54;
    private const int RESERVED = 0, BMP_MAGIC = 0x4D42, BITS_PER_PIXEL = 32, PLANES = 1, DIB_BYTES = 40;
    private const int NO_PALETTE = 0, PIXELS_PER_METER = 2835, UNCOMPRESSED = 0;
    internal const int DISPLAY_ERROR = 4;
    private const int GL_MAJOR = 4, GL_MINOR = 5, DOUBLE_BUFFER = 1, WINDOW_TIMEOUT = 40000, EXIT_OK = 0;
    private const int POLL = 0, LEFT_MOUSE = 1, POLL_INTERVAL = 4;
    private const double BOOT_STEP = 0.4;
    private const string LOGOS = "/sonic_boom_boot_logos.bk2";
    private const string TITLE_MOVIE = "/start_press_a_view_bg.bk2", SAVE_PATH = "/vol/save/game_03.sav";
    private const string SLOT_TWO = "game_02.sav", SLOT_THREE = "game_03.sav", BMP = ".bmp";
    private const string PAD_BMP = "_gamepad.bmp";
    private const string WINDOW_NAME = "Sonic Boom: Rise of Lyric (Boom Recompiled)";
    private const string WINDOW_LOG = "[display] window open", CLOSE_LOG = "[display] window closed";
    private const string MINUS_KEY = "-", PLUS_KEY = "+", STICK_RIGHT = "LSTICK_RIGHT";
    private const string STICK_LEFT = "LSTICK_LEFT", STICK_DOWN = "LSTICK_DOWN", STICK_UP = "LSTICK_UP";
    private const float DEADZONE = 0.15f, AXIS_MAX = 32767f;

    public const int WIDTH = 1280, HEIGHT = 720;

    private static int _frames;
    private static int _titleFrame = -FRAME_PENDING, _filesFrame = -FRAME_PENDING;
    private static volatile bool _bootMovie, _fastMenu;

    internal static void AdvanceBootAnimation(Cpu c)
    {
        if (!_bootMovie || c.f1 <= 0 || c.r4 != NORMAL_ADVANCE) return;

        c.f1 = BOOT_STEP;
        c.r4 = BOOT_FRAMES;
        _fastMenu = true;
    }

    internal static void MenuFileOpened(string path)
    {
        const string pause = "/logbook_bg_01.bk2";
        if (Misc.MOUSE.Active && (path.EndsWith(pause, StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(TITLE_MOVIE, StringComparison.OrdinalIgnoreCase))) Misc.MOUSE.Release();

        if (!MenuStartup.Waiting) return;

        if (path.EndsWith(LOGOS, StringComparison.OrdinalIgnoreCase))
            _bootMovie = true;
        if (path.EndsWith(TITLE_MOVIE, StringComparison.OrdinalIgnoreCase)
            && Interlocked.CompareExchange(ref _titleFrame, _frames, -FRAME_PENDING) == -FRAME_PENDING)
        {
            MenuStartup.TitleLoaded();
            Log.Write(string.Format(TITLE_LOG, _titleFrame));
        }

        if (!path.Equals(SAVE_PATH, StringComparison.OrdinalIgnoreCase) || _titleFrame < 0 ||
            Interlocked.CompareExchange(ref _filesFrame, _frames, -FRAME_PENDING) != -FRAME_PENDING) return;

        Log.Write(string.Format(FILE_LOG, _filesFrame));
    }

    private static uint _AdvanceTitle(int frame)
    {
        if (_filesFrame >= 0) return _AdvanceFiles(frame);

        return _PulseTitle(frame);
    }

    private static uint _AdvanceFiles(int frame)
    {
        var age = frame - _filesFrame;
        var confirm = _fastMenu ? FAST_CONFIRM : CONFIRM;
        if (age < confirm) return NO_INPUT;

        if (age < confirm + (_fastMenu ? FAST_PRESS : PRESS))
        {
            if (!File.Exists(Path.Combine(Fs.SaveRoot, SLOT_TWO)) &&
                !File.Exists(Path.Combine(Fs.SaveRoot, SLOT_THREE))) return A;

            MenuStartup.ParkAtMenu();
        }
        else if (age >= (_fastMenu ? FAST_PARK : PARK)) MenuStartup.ParkAtMenu();
        return NO_INPUT;
    }

    private static uint _PulseTitle(int frame)
    {
        if (_titleFrame >= 0)
        {
            var age = frame - _titleFrame;
            if (_fastMenu ? age >= FAST_TITLE && age % FAST_PERIOD < FAST_PULSE : age >= TITLE_READY && age % TITLE_PERIOD < TITLE_PULSE) return PLUS;
        }

        return NO_INPUT;
    }
    internal static readonly StoryInput? STORY =
        GameLaunch.Arguments.Contains("--headless") && GameLaunch.Arguments.Contains("--step-input") ? new() : null;
    private static bool _scriptStick;

    public static readonly HashSet<int> SCREENSHOT_FRAMES = new();
    public static string? ScreenshotPath;
    public static readonly List<(int From, int To, uint Buttons)> PRESSES = new();

    private static volatile ScreenMode _mode = ScreenLayout.FromArguments(ScreenMode.Single);
    private static volatile bool _expand;

    internal static int Source(bool pad) => HashCode.Combine(_mode, _expand, pad);

    internal static (SDL_Rect Tv, SDL_Rect Pad) Screens()
    {
        var full = new SDL_Rect { w = WIDTH, h = HEIGHT };
        if (_expand) return (full, full);

        return _mode switch
        {
            ScreenMode.SideBySide => (new SDL_Rect { y = SIDE_Y, w = HALF_WIDTH, h = HALF_HEIGHT }, new SDL_Rect { x = HALF_WIDTH, y = SIDE_Y, w = HALF_WIDTH, h = HALF_HEIGHT }),
            ScreenMode.Inset => (full, new SDL_Rect { x = INSET_X, y = INSET_Y, w = INSET_WIDTH, h = INSET_HEIGHT }),
            _ => (full, default)
        };
    }

    internal static SDL_Rect Inset(SDL_Rect pad, float width)
    {
        pad.x = Math.Max(NO_INPUT, (int)MathF.Round(width) - (WIDTH - pad.x));
        return pad;
    }

    internal static int TouchAt(float x, float y, int width, int height, bool secondary = false)
    {
        var pad = secondary ? new SDL_Rect { w = WIDTH, h = HEIGHT } : Screens().Pad;
        var view = WideView.Fit(width, height, !secondary && _mode == ScreenMode.Inset && !_expand && Renderer.WideTv);
        var (lx, ly, scale) = (view.X, view.Y, view.Scale);
        if (view.Width != WIDTH) pad = Inset(pad, view.Width);
        if (pad.w == 0 || scale <= 0) return NO_INPUT;

        var u = ((x - lx) / scale - pad.x) / pad.w;
        var v = ((y - ly) / scale - pad.y) / pad.h;
        return VpadTouch.Pack(u, v);
    }
    public static int TraceImportsFrom = -FRAME_PENDING, TraceImportsTo = -FRAME_PENDING;
    public static readonly int TEAL_SCAN_FROM = int.TryParse(Environment.GetEnvironmentVariable("BOOM_TEAL_SCAN"), out var t) ? t : 0;
    public static readonly List<(int From, int To)> DISPATCH_WINDOWS = new();
    public static readonly List<(int From, int To)> CALL_WINDOWS = new();

    private static TaskCompletionSource<Launcher.MenuPreview?>? _snapshot;

    private static Launcher.MenuPreview? _Snapshot()
    {
        const int timeoutMs = 120;
        var request = new TaskCompletionSource<Launcher.MenuPreview?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _snapshot, request);
        if (request.Task.Wait(timeoutMs)) return request.Task.Result;

        Interlocked.CompareExchange(ref _snapshot, null, request);
        return null;
    }

    public static void FrameShown(Func<bool, (uint[] Pixels, int W, int H)?> read)
    {
        if (Volatile.Read(ref _snapshot) != null && Interlocked.Exchange(ref _snapshot, null) is { } request)
            request.SetResult(Launcher.MenuPreview.Television(read));

        var n = Interlocked.Increment(ref _frames);
        if (TEAL_SCAN_FROM > 0 && n >= TEAL_SCAN_FROM && read(false) is { } scan)
        {

            var teal = scan.Pixels.Where((_, index) => index % PIXEL_STRIDE == 0).Count(_IsTeal);
            Log.Write(string.Format(TEAL_LOG, n, teal));
        }

        if (TraceImportsFrom >= 0) Hle.TraceImports = n >= TraceImportsFrom && n <= TraceImportsTo;
        if (CALL_WINDOWS.Count != 0 || DISPATCH_WINDOWS.Count != 0) _Trace(n);
        _Capture(read, n);
        if (STORY is null) _Input(n);
        else
        {
            if (MenuStartup.Waiting) _AdvanceTitle(n);
            STORY.Advance(n, capturePad =>
            {
                var tv = read(false) ?? throw new InvalidOperationException("TV frame unavailable.");
                _SaveBmp($"story-{n:D7}.bmp", tv.Pixels, tv.W, tv.H, n);
                if (!capturePad) return;
                var pad = read(true) ?? throw new InvalidOperationException("GamePad frame unavailable.");
                _SaveBmp($"pad-{n:D7}.bmp", pad.Pixels, pad.W, pad.H, n);
            });
        }
    }

    private static bool _IsTeal(uint pixel)
    {
        var b = (int)Mask(pixel, CHANNEL_MASK);
        var g = (int)Extract(pixel, GREEN_SHIFT, CHANNEL_MASK);
        var r = (int)Extract(pixel, RED_SHIFT, CHANNEL_MASK);
        return r < RED_MAX && g is > GREEN_MIN and < GREEN_MAX && b is > BLUE_MIN and < BLUE_MAX
            && g - b is > DELTA_MIN and < DELTA_MAX;
    }

    private static void _Trace(int n)
    {
        CALL_WINDOWS.ForEach(window =>
        {
            var (from, to) = window;
            if (n == from) FunctionTrace.Begin();
            if (n == to) FunctionTrace.End(string.Format(CALL_PATH, from, to));
        });

        DISPATCH_WINDOWS.ForEach(window =>
        {
            var (from, to) = window;
            if (n != to && n != from) return;

            if (n == from) Guest.DispatchCounts = new();
            if (n != to || Guest.DispatchCounts is not { } dc) return;

            Guest.DispatchCounts = null;
            File.WriteAllLines(string.Format(DISPATCH_PATH, from, to), dc.OrderBy(k => k.Key).Select(k => string.Format(DISPATCH_ENTRY, k.Key, k.Value)));
            Log.Write(string.Format(DISPATCH_LOG, from, to, dc.Count));
        });
    }

    private static void _Capture(Func<bool, (uint[] Pixels, int W, int H)?> read, int n)
    {
        if (ScreenshotPath is not null && SCREENSHOT_FRAMES.Contains(n))
        {
            var name = Path.Combine(Path.GetDirectoryName(ScreenshotPath)!, string.Format(SCREENSHOT_NAME, Path.GetFileNameWithoutExtension(ScreenshotPath), n));
            if (read(false) is { } tv) _SaveBmp(name + BMP, tv.Pixels, tv.W, tv.H, n);
            if (read(true) is { } drc) _SaveBmp(name + PAD_BMP, drc.Pixels, drc.W, drc.H, n);
        }

        if (!MenuStartup.Waiting || !MenuStartup.CAPTURE || _titleFrame < 0 ||
            n - _titleFrame != (_fastMenu ? FAST_PREVIEW : TITLE_READY) || read(false) is not { } preview) return;

        MenuStartup.SavePreview(preview.Pixels, preview.W, preview.H);
    }

    private static uint _Script(int n, uint buttons)
    {
        return PRESSES.Aggregate(buttons, (value, press) =>
            n >= press.From && n <= press.To ? Combine(value, press.Buttons) : value);
    }

    private static float _Axis(uint buttons, uint positive, uint negative)
    {
        if (HasAny(buttons, positive)) return FULL_AXIS;

        return HasAny(buttons, negative) ? -FULL_AXIS : NO_INPUT;
    }

    private static void _Input(int n)
    {
        uint scripted = MenuStartup.Waiting ? _AdvanceTitle(n) : NO_INPUT;
        if (PRESSES.Count > 0) scripted = _Script(n, scripted);
        Misc.ScriptButtons = Mask(scripted, BUTTON_MASK);
        if (!HasAny(scripted, STICK_MASK) && !_scriptStick) return;

        _scriptStick = HasAny(scripted, STICK_MASK);
        var lx = _Axis(scripted, STICK_BIT_RIGHT, STICK_BIT_LEFT);
        var ly = _Axis(scripted, STICK_BIT_UP, STICK_BIT_DOWN);
        Misc.SetSticks(lx, ly, NO_INPUT, NO_INPUT);
    }

    private static void _SaveBmp(string path, uint[] pixels, int width, int height, int frame)
    {
        using var f = File.Create(path);
        using var w = new BinaryWriter(f);
        var size = HEADER_BYTES + pixels.Length * PIXEL_BYTES;
        w.Write((ushort)BMP_MAGIC); w.Write(size); w.Write(RESERVED); w.Write(HEADER_BYTES);
        w.Write(DIB_BYTES); w.Write(width); w.Write(-height); w.Write((ushort)PLANES); w.Write((ushort)BITS_PER_PIXEL);
        w.Write(UNCOMPRESSED); w.Write(pixels.Length * PIXEL_BYTES); w.Write(PIXELS_PER_METER); w.Write(PIXELS_PER_METER); w.Write(NO_PALETTE); w.Write(NO_PALETTE);
        Array.ForEach(pixels, w.Write);
        Log.Write(string.Format(SAVED_LOG, frame, path));
    }
}
