using static BitHelper;
using SDL;
using static SDL.SDL3;

namespace Boom.Ctr;

public static unsafe partial class Display
{
    private struct ScriptedInput(long frame) : IPixelVisitor
    {
        public uint Buttons;

        public void Visit(int index)
        {
            var (from, to, buttons) = PRESSES[index];
            if (frame < from || frame > to) return;

            Buttons = Combine(Buttons, buttons);
        }
    }

    private readonly struct Columns(uint address, uint[] pixels, int width, uint format, uint stride, uint bpp, bool wide) : IPixelVisitor
    {
        public void Visit(int x)
        {
            var column = address + (uint)(wide ? WIDE_SAMPLES * x : x) * stride;
            var rows = new Rows(column, pixels, x, width, format, stride, bpp, wide);
            PixelTraversal.Apply(ref rows, FIRST_ITEM, LCD_HEIGHT);
        }
    }

    private readonly struct Rows(uint column, uint[] pixels, int x, int width, uint format, uint stride, uint bpp, bool wide) : IPixelVisitor
    {
        private uint _Read(uint a) => format switch
        {
            0 => Combine(ShiftRight(M.R32(a), ALPHA_BITS), OPAQUE),
            BGR8 => Combine(Combine(Combine(M.R8(a), ShiftLeft(M.R8(a + 1), GREEN_SHIFT)), ShiftLeft(M.R8(a + RED_OFFSET), RED_SHIFT)), OPAQUE),
            RGB565 => _Rgb565(M.R16(a)),
            RGB5A1 => _Rgb5A1(M.R16(a)),
            _ => _Rgba4(M.R16(a)),
        };

        public void Visit(int y)
        {
            var a = column + (uint)(LAST_ROW - y) * bpp;
            var p = _Read(a);
            if (wide)
            {
                var q = _Read(a + stride);
                p = Combine(OPAQUE, ShiftRight(Mask(p, EVEN_CHANNELS), HALF_SHIFT) + ShiftRight(Mask(q, EVEN_CHANNELS), HALF_SHIFT));
            }

            pixels[y * width + x] = p;
        }
    }

    private const int WIDE_SAMPLES = 2, ALPHA_BITS = 8, RED_OFFSET = 2, RGB565 = 2, RGB5A1 = 3;
    private const int LAST_ROW = 239, EVEN_CHANNELS = 0xFEFEFE, HALF_SHIFT = 1, START_BLUE = 180;
    private const int START_RED = 100, START_GREEN = 110, BADGE_Y = 185, WHITE_MASK = 0xE0E0E0;
    private const int BLUE_LEFT = 170, BLUE_CENTER = 186, BLUE_RIGHT = 220, WHITE_LEFT = 130;
    private const int WHITE_RIGHT = 145, STABLE_FRAMES = 24, NO_INPUT = 0, RESET_FRAMES = 0;
    private const int CONFIRM_HOLD = 16, START_HOLD = 12, START_INTERVAL = 48, RETRY_INTERVAL = 180;
    private const int HEADING_X = 96, HEADING_RISE = 8, HEADING_WIDTH = 128, HEADING_HEIGHT = 17;
    private const int GOLD_BLUE = 80, GOLD_MIN_GREEN = 100, GOLD_MAX_GREEN = 210, CHANNEL = 255;
    private const int GOLD_RED = 220, GOLD_THRESHOLD = 300, MESSAGE_LEFT = 65, MESSAGE_GAP = 34;
    private const int MESSAGE_WIDTH = 190, MESSAGE_HEIGHT = 51, LIGHT_MASK = 0xC0C0C0, FULL_SAMPLE = 1;
    private const int TEXT_THRESHOLD = 450, RANGE_INDEX = 1, END_INDEX = 1, TOP_SCREEN = 0, BOTTOM_SCREEN = 1;
    private const int LOG_INTERVAL = 60, PRESSED = 1, IDLE = 0, COMMAND_LIST = 1, FILL = 2, TRANSFER = 3;
    private const int COPY = 4, RESET_COUNT = 0, MAX_LOGS = 40, FORMAT_MASK = 7;
    private const uint RGBA_BYTES = 4u;
    private const int BGR8 = 1;
    private const uint BGR_BYTES = 3u, PACKED_BYTES = 2u;
    private const int WIDE_FLAG = 0x40, EXPAND_FIVE = 3, REPEAT_FIVE = 2, EXPAND_SIX = 2, REPEAT_SIX = 4;
    private const int GREEN_SIX_SHIFT = 5, SIX_MASK = 63, RED_FIVE_SHIFT = 11, GREEN_FIVE_SHIFT = 6;
    private const int BLUE_FIVE_SHIFT = 1, FIVE_MASK = 31;
    private const uint OPAQUE = 0xFF000000;
    private const int RED_NIBBLE = 12, RED_SHIFT = 16, GREEN_NIBBLE = 8, GREEN_SHIFT = 8, BLUE_NIBBLE = 4;
    private const int NIBBLE_MASK = 15, REPLICATE_NIBBLE = 17, LCD_HEIGHT = 240, TOUCH_INSET = 40;
    private const int BOTTOM_WIDTH = 320, TOP_WIDTH = 400, CANVAS_HEIGHT = 480, BMP_MARKER = 0x4D42;
    private const int RESERVED = 0, HEADER_BYTES = 54, INFO_BYTES = 40, PLANE_COUNT = 1, PIXEL_BITS = 32;
    private const int UNCOMPRESSED = 0, PIXEL_BYTES = 4, PPM = 2835, PALETTE_SIZE = 0, IMPORTANT_COLORS = 0;

    private const string CIRCLE_UP_NAME = "CUP", CIRCLE_DOWN_NAME = "CDOWN", CIRCLE_LEFT_NAME = "CLEFT", CIRCLE_RIGHT_NAME = "CRIGHT";
    private const int FIRST_ITEM = 0, CRYSTAL_QUESTION = 22, ICE_QUESTION = 45;
    private const string SCREENSHOT_OPTION = "--screenshot", PRESS_OPTION = "--press";
    private const char FRAME_SEPARATOR = ',', BUTTON_SEPARATOR = '@', RANGE_SEPARATOR = '-';
    private const string SHOT_NAME = "shot_{0}.bmp", LAYOUT_NAME = "layout_{0}.bmp", SHOT_LOG = "[display] screenshot ";
    private const string SKIP_LOG = "[gpu] skipped draws: ", SKIP_SEPARATOR = ", ", SKIP_COUNT = "{0} x{1}";
    private const string FRAME_LOG = "[gpu] frame {0}: GX dma {1} lists {2} fill {3} transfer {4} copy {5}, draws {6}";
    private const string FRAMEBUFFER_LOG = "[display] screen {0} framebuffer 0x{1:X8} stride {2} format 0x{3:X}";
    private const string RETRY_LOG = "[menu] retry START at ", START_LOG = "[menu] START at ", STREET_LOG = "[menu] StreetPass off at ";
    public const int WIDTH = ScreenLayout.CANVAS_WIDTH, HEIGHT = ScreenLayout.CANVAS_HEIGHT;
    private static readonly bool CAPTURE_LAYOUT = Environment.GetCommandLineArgs().Contains("--capture-layout");

    private static readonly uint[] TOP = new uint[TOP_WIDTH * LCD_HEIGHT], BOTTOM = new uint[BOTTOM_WIDTH * LCD_HEIGHT];
    private static readonly object GATE = new();
    private static long _frame;
    private static int _promptFrames;
    private static long _release, _show;
    private static uint _button;
    private static long _retryStreetPass;

    private static uint _AdvanceTitle(long frame)
    {
        if (frame < _release) return _button;

        if (frame < _show) return NO_INPUT;

        bool Blue(int x)
        {
            var p = BOTTOM[BADGE_Y * BOTTOM_WIDTH + x];
            return Mask(p, CHANNEL) > START_BLUE && Extract(p, RED_SHIFT, CHANNEL) < START_RED && Extract(p, GREEN_SHIFT, CHANNEL) < START_GREEN;
        }

        bool White(int x) => Mask(BOTTOM[BADGE_Y * BOTTOM_WIDTH + x], WHITE_MASK) == WHITE_MASK;
        var start = Blue(BLUE_LEFT) && Blue(BLUE_CENTER) && Blue(BLUE_RIGHT) && White(WHITE_LEFT) && White(WHITE_RIGHT);
        if (_show != 0)
        {
            if (!start) { MenuStartup.ParkAtMenu(); return NO_INPUT; }

            _show = frame + START_INTERVAL;
            _release = frame + START_HOLD;
            Runtime.Log(RETRY_LOG + frame);
            return START;
        }

        var streetPass = !start && frame >= _retryStreetPass && _StreetPassQuestion();
        if (!start && !streetPass) { _promptFrames = RESET_FRAMES; return NO_INPUT; }

        if (++_promptFrames < STABLE_FRAMES) return NO_INPUT;

        _promptFrames = RESET_FRAMES;
        _release = frame + (streetPass ? CONFIRM_HOLD : START_HOLD);
        if (start)
        {
            MenuStartup.TitleLoaded();
            Runtime.Log(START_LOG + frame);
            if (MenuStartup.CAPTURE) MenuStartup.SavePreview(TOP, TOP_WIDTH, LCD_HEIGHT);
            _show = frame + START_INTERVAL;
            return _button = START;
        }

        Runtime.Log(STREET_LOG + frame);
        _retryStreetPass = frame + RETRY_INTERVAL;
        return _button = A;
    }

    private static bool _StreetPassQuestion() => _StreetPassAt(CRYSTAL_QUESTION) || _StreetPassAt(ICE_QUESTION);

    private static bool _StreetPassAt(int y)
    {
        var heading = new ScreenComposition.Rect(HEADING_X, y - HEADING_RISE, HEADING_WIDTH, HEADING_HEIGHT);
        int gold = ScreenComposition.Count(BOTTOM, BOTTOM_WIDTH, heading, static p =>
            Mask(p, CHANNEL) < GOLD_BLUE && Extract(p, GREEN_SHIFT, CHANNEL) is > GOLD_MIN_GREEN and < GOLD_MAX_GREEN && Extract(p, RED_SHIFT, CHANNEL) > GOLD_RED, FULL_SAMPLE);
        if (gold < GOLD_THRESHOLD) return false;

        var message = new ScreenComposition.Rect(MESSAGE_LEFT, y + MESSAGE_GAP, MESSAGE_WIDTH, MESSAGE_HEIGHT);
        return ScreenComposition.Count(BOTTOM, BOTTOM_WIDTH, message, static p => Mask(p, LIGHT_MASK) == LIGHT_MASK, FULL_SAMPLE) > TEXT_THRESHOLD;
    }

    public static readonly HashSet<long> SCREENSHOT_FRAMES = new();
    public static readonly List<(long From, long To, uint Buttons)> PRESSES = new();

    static Display()
    {
        var args = Environment.GetCommandLineArgs();
        Array.ForEach(Enumerable.Range(0, args.Length - 1).ToArray(), i =>
        {
            if (args[i] == SCREENSHOT_OPTION) SCREENSHOT_FRAMES.UnionWith(args[i + 1].Split(FRAME_SEPARATOR).Select(long.Parse));
            else if (args[i] == PRESS_OPTION)
            {
                var press = args[i + 1].Split(BUTTON_SEPARATOR);
                var range = press[RANGE_INDEX].Split(RANGE_SEPARATOR);
                PRESSES.Add((long.Parse(range[0]), long.Parse(range[END_INDEX]), ButtonByName(press[0])));
            }
        });
    }

    public const uint A = 0x1, B = 0x2, SELECT = 0x4, START = 0x8, RIGHT = 0x10, LEFT = 0x20, UP = 0x40,
        DOWN = 0x80, R = 0x100, L = 0x200, X = 0x400, Y = 0x800, ZL = 0x4000, ZR = 0x8000;

    private const uint CIRCLE_RIGHT = 0x10000000u, CIRCLE_LEFT = 0x20000000u, CIRCLE_UP = 0x40000000u, CIRCLE_DOWN = 0x80000000u, CIRCLE = 0xF0000000u;

    public static uint ButtonByName(string name) => name.ToUpperInvariant() switch
    {
        nameof(A) => A, nameof(B) => B, nameof(X) => X, nameof(Y) => Y, nameof(L) => L, nameof(R) => R, nameof(ZL) => ZL, nameof(ZR) => ZR,
        nameof(START) => START, nameof(SELECT) => SELECT, nameof(UP) => UP, nameof(DOWN) => DOWN, nameof(LEFT) => LEFT, nameof(RIGHT) => RIGHT,
        CIRCLE_UP_NAME => CIRCLE_UP, CIRCLE_DOWN_NAME => CIRCLE_DOWN, CIRCLE_LEFT_NAME => CIRCLE_LEFT, CIRCLE_RIGHT_NAME => CIRCLE_RIGHT,
        _ => throw new ArgumentException($"unknown button {name}"),
    };

    public static void OnVBlank()
    {
        var frame = Interlocked.Increment(ref _frame);
        var input = new ScriptedInput(frame);
        PixelTraversal.Apply(ref input, FIRST_ITEM, PRESSES.Count);
        uint scripted = input.Buttons;
        if (Gpu.GpuThread.Headless) _ScriptCircle(scripted);

        var gsp = Gsp.INSTANCE;
        lock (GATE)
        {
            _Latch(gsp, TOP_SCREEN, TOP, TOP_WIDTH);
            _Latch(gsp, BOTTOM_SCREEN, BOTTOM, BOTTOM_WIDTH);
            if (MenuStartup.Waiting) scripted = Combine(scripted, _AdvanceTitle(frame));
            if (!MenuStartup.Waiting) ScreenComposition.Observe(TOP, BOTTOM, frame);
        }

        Hid.Scripted = Without(scripted, CIRCLE);
        if (SCREENSHOT_FRAMES.Contains(frame))
        {
            var shot = string.Format(SHOT_NAME, frame);
            lock (GATE) _SaveBmp(shot);
            if (CAPTURE_LAYOUT)
                Gpu.GpuThread.Invoke(() => LcdRenderer.Capture(string.Format(LAYOUT_NAME, frame), _Upload()));
            Runtime.Log(SHOT_LOG + shot);
        }

        if (frame % LOG_INTERVAL == 0) _LogFrame(frame);

        Interlocked.Increment(ref Gpu.Pica.Frame);
        if (MenuStartup.Waiting) return;

        Gpu.GpuThread.PostPresent();
    }

    private static void _ScriptCircle(uint scripted)
    {
        Hid.SetCircle((HasAny(scripted, CIRCLE_RIGHT) ? PRESSED : IDLE) - (HasAny(scripted, CIRCLE_LEFT) ? PRESSED : IDLE),
            (HasAny(scripted, CIRCLE_UP) ? PRESSED : IDLE) - (HasAny(scripted, CIRCLE_DOWN) ? PRESSED : IDLE));
    }

    private static void _LogFrame(long frame)
    {
        var g = Gsp.GX_COUNTS;
        lock (Gpu.Pica.SKIPS)
        {
            if (Gpu.Pica.SKIPS.Count > 0)
                Runtime.Log(SKIP_LOG + string.Join(SKIP_SEPARATOR, Gpu.Pica.SKIPS.Select(k => string.Format(SKIP_COUNT, k.Key, k.Value))));
            Gpu.Pica.SKIPS.Clear();
        }

        Runtime.Log(string.Format(FRAME_LOG, frame,
            Interlocked.Exchange(ref g[0], RESET_COUNT), Interlocked.Exchange(ref g[COMMAND_LIST], RESET_COUNT),
            Interlocked.Exchange(ref g[FILL], RESET_COUNT), Interlocked.Exchange(ref g[TRANSFER], RESET_COUNT),
            Interlocked.Exchange(ref g[COPY], RESET_COUNT), Interlocked.Exchange(ref Gpu.Pica.Draws, RESET_COUNT)));
    }

    private static readonly (uint, uint, uint)[] LAST_INFO = new (uint, uint, uint)[2];
    private static int _infoLogged;

    static partial void _BeginLcdRead(int screen, uint address, ref long ticket);
    static partial void _EndLcdRead(int screen, long ticket);

    private static void _Latch(Gsp gsp, int screen, uint[] pixels, int width)
    {
        var info = gsp.CurrentFramebuffer(screen);
        if (info != LAST_INFO[screen])
        {
            LAST_INFO[screen] = info;
            if (_infoLogged++ < MAX_LOGS) Runtime.Log(string.Format(FRAMEBUFFER_LOG, screen, info.Address, info.Stride, info.Format));
        }

        const long noTransfer = 0;
        long ticket = noTransfer;
        _BeginLcdRead(screen, info.Address, ref ticket);
        if (info.Address == 0 || M.Region(info.Address).Size == 0) return;

        var format = Mask(info.Format, FORMAT_MASK);
        var bpp = format switch { 0 => RGBA_BYTES, BGR8 => BGR_BYTES, _ => PACKED_BYTES };
        var stride = info.Stride != 0 ? info.Stride : LCD_HEIGHT * bpp;
        var wide = screen == 0 && HasAny(info.Format, WIDE_FLAG);
        var columns = new Columns(info.Address, pixels, width, format, stride, bpp, wide);
        PixelTraversal.Apply(ref columns, FIRST_ITEM, width);
        _EndLcdRead(screen, ticket);
    }

    private static uint _Expand5(uint v) => Combine(ShiftLeft(v, EXPAND_FIVE), ShiftRight(v, REPEAT_FIVE));
    private static uint _Expand6(uint v) => Combine(ShiftLeft(v, EXPAND_SIX), ShiftRight(v, REPEAT_SIX));
    private static uint _Rgb565(uint p) => Combine(Combine(Combine(OPAQUE, ShiftLeft(_Expand5(ShiftRight(p, RED_FIVE_SHIFT)), RED_SHIFT)), ShiftLeft(_Expand6(Extract(p, GREEN_SIX_SHIFT, SIX_MASK)), GREEN_SHIFT)), _Expand5(Mask(p, FIVE_MASK)));
    private static uint _Rgb5A1(uint p) => Combine(Combine(Combine(OPAQUE, ShiftLeft(_Expand5(ShiftRight(p, RED_FIVE_SHIFT)), RED_SHIFT)), ShiftLeft(_Expand5(Extract(p, GREEN_FIVE_SHIFT, FIVE_MASK)), GREEN_SHIFT)), _Expand5(Extract(p, BLUE_FIVE_SHIFT, FIVE_MASK)));
    private static uint _Rgba4(uint p) => Combine(Combine(Combine(OPAQUE, ShiftLeft(ShiftRight(p, RED_NIBBLE) * REPLICATE_NIBBLE, RED_SHIFT)), ShiftLeft(Extract(p, GREEN_NIBBLE, NIBBLE_MASK) * REPLICATE_NIBBLE, GREEN_SHIFT)), Extract(p, BLUE_NIBBLE, NIBBLE_MASK) * REPLICATE_NIBBLE);

    private static void _SaveBmp(string path)
    {
        var canvas = new uint[TOP_WIDTH * CANVAS_HEIGHT];
        TOP.CopyTo(canvas, FIRST_ITEM);
        Array.ForEach(Enumerable.Range(0, LCD_HEIGHT).ToArray(), y =>
            Array.Copy(BOTTOM, y * BOTTOM_WIDTH, canvas, (LCD_HEIGHT + y) * TOP_WIDTH + TOUCH_INSET, BOTTOM_WIDTH));

        WriteBmp(path, canvas, TOP_WIDTH, CANVAS_HEIGHT, true);
    }

    internal static void WriteBmp(string path, uint[] canvas, int W, int H, bool topDown)
    {
        using var f = File.Create(path);
        using var w = new BinaryWriter(f);
        w.Write((ushort)BMP_MARKER); w.Write(HEADER_BYTES + W * H * PIXEL_BYTES); w.Write(RESERVED); w.Write(HEADER_BYTES);
        w.Write(INFO_BYTES); w.Write(W); w.Write(topDown ? -H : H); w.Write((ushort)PLANE_COUNT); w.Write((ushort)PIXEL_BITS); w.Write(UNCOMPRESSED); w.Write(W * H * PIXEL_BYTES);
        w.Write(PPM); w.Write(PPM); w.Write(PALETTE_SIZE); w.Write(IMPORTANT_COLORS);
        Array.ForEach(canvas, w.Write);
    }

}
