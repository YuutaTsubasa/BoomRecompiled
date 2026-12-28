using static BitHelper;
namespace Boom.Ctr;

internal static partial class ScreenComposition
{
    internal readonly record struct Rect(int X, int Y, int W, int H);
    internal enum Style { Plain, Backdrop, Card, Round, Subtitle, Pointer, Tile, CrystalHint, FireHint, CrystalOpen, FireOpen }
    internal readonly record struct Layer(bool Touch, Rect Source, Rect Destination, Style Style = Style.Plain);

    private struct TouchMapper(float x, float y, Layer[] layers) : IPixelVisitor
    {
        public ushort X, Y;
        public bool Hit;

        public void Visit(int index)
        {
            if (Hit) return;

            var layer = layers[index];
            if (!layer.Touch || layer.Style == Style.Subtitle || layer.Style >= Style.CrystalHint) return;

            var r = Destination(layer, layers);
            float u = (x - r.X) / r.W, v = (y - r.Y) / r.H;
            if (!(u >= 0 && u < UNIT && v >= 0 && v < UNIT)) return;

            if (layer.Style is Style.Round or Style.Card)
            {
                float radius = layer.Style == Style.Round ? Math.Min(r.W, r.H) * HALF : Math.Min(MAX_RADIUS, r.H * CORNER_RATIO);
                float dx = Math.Max(EMPTY, radius - Math.Min(u, UNIT - u) * r.W);
                float dy = Math.Max(EMPTY, radius - Math.Min(v, UNIT - v) * r.H);
                if (dx * dx + dy * dy > radius * radius) return;
            }

            X = (ushort)(layer.Source.X + u * layer.Source.W);
            Y = (ushort)(layer.Source.Y + v * layer.Source.H);
            Hit = true;
        }
    }

    private struct PortraitMask(uint[] bottom, Layer[] layers) : IPixelVisitor
    {
        public int Value;

        public void Visit(int i)
        {
            var r = layers[i].Source;
            var center = new Rect(r.X + r.W / PORTRAIT_INSET, r.Y + r.H / PORTRAIT_INSET, r.W / PORTRAIT_SCALE, r.H / PORTRAIT_SCALE);
            bool mandatory = FireAndIce && i == FIRST_SLOT;
            if (!mandatory && Count(bottom, BOTTOM.W, center, static p =>
                _BlueChannel(p) > PORTRAIT_LIGHT || _Green(p) > PORTRAIT_LIGHT || _Red(p) > PORTRAIT_LIGHT)
                <= center.W * center.H / PORTRAIT_DENSITY) return;

                Value = Combine(Value, SignedFlag(i));
        }
    }

    private readonly struct PortraitPacking(Layer[] layers, int mask, List<Layer> hud) : IPixelVisitor
    {
        public void Visit(int i)
        {
            if (!HasAny(mask, SignedFlag(i))) return;

            hud.Add(layers[i] with { Destination = layers[hud.Count].Destination });
        }
    }

    private struct SampleRows(uint[] pixels, int stride, Rect area, Func<uint, bool> test, int step) : IPixelVisitor
    {
        internal int Count;

        public void Visit(int index)
        {
            int y = area.Y + index * step;
            var row = new SampleColumns(pixels, y * stride + area.X, test, step);
            PixelTraversal.Apply(ref row, FIRST_SAMPLE, _Samples(area.W, step));
            Count += row.Count;
        }
    }

    private struct SampleColumns(uint[] pixels, int start, Func<uint, bool> test, int step) : IPixelVisitor
    {
        internal int Count;

        public void Visit(int index)
        {
            if (!test(pixels[start + index * step])) return;

            Count++;
        }
    }

    private const int PORTRAIT_INSET = 4, PORTRAIT_SCALE = 2, PORTRAIT_LIGHT = 90, PORTRAIT_DENSITY = 20;
    private const int WOOD_RED = 134, WOOD_GREEN = 156, WOOD_BLUE = 68, COG_RED = 90, COG_BLUE = 170;
    private const int COG_GREEN = 78, COG_COLOR_PIXELS = 26, COG_WHITE_PIXELS = 24, SHARD_RED = 170;
    private const int SHARD_BLUE = 160, SHARD_GREEN = 160, SHARD_PIXELS = 20, MAP_RED = 150, MAP_BLUE = 166;
    private const int MAP_GREEN = 160, MAP_PIXELS = 20, TITLE_GOLD_PIXELS = 880, TITLE_RED_MIN = 182;
    private const int TITLE_GREEN_MAX = 95, TITLE_BLUE_MAX = 64, TITLE_RED_PIXELS = 220, TIMER_MIN = 9;
    private const int TIMER_MAX = 95, RING_MIN = 9, FIRE_BUTTON_MIN = 36, CRYSTAL_RIGHT_MIN = 100;
    private const int CRYSTAL_LEFT_MIN = 35, EXIT_BLUE_MIN = 90, BUBBLE_RED = 170, BUBBLE_GREEN = 125;
    private const int BUBBLE_BLUE = 110, BUBBLE_WARMTH = 12, BUBBLE_PIXELS = 310, TEXT_PIXELS = 16;
    private const int PANEL_PIXELS = 650, DARK_HEADER = 550, DARK_TIP = 900, LOADING_RED = 200;
    private const int LOADING_GREEN = 110, LOADING_BLUE = 85, HEADING_PIXELS = 18, SKY_PIXELS = 560;
    private const int ISLAND_BLUE = 190, ISLAND_RED = 200, ISLAND_PIXELS = 440, CLOUD_MIN = 10;

    private const int FIRST_SAMPLE = 0, SAMPLE_STEP = 2, COARSE = 4;
    private const int NO_SCENE = -100, NO_MASK = -1, EMPTY = 0, FIRST_SLOT = 1;
    private const int MOVIE_LINGER = 15, MENU_LINGER = 8, STAGE_LINGER = 10, MAP_LINGER = 40;
    private const int FIRE_SLOTS = 5, CRYSTAL_SLOTS = 4, SIGN_THRESHOLD = 250;
    private const int RED_SHIFT = 16, GREEN_SHIFT = 8, CHANNEL_MASK = 255;
    private const int WHITE_MASK = 0xe0e0e0, DARK_MASK = 0xc0c0c0;
    private const int MIN_SCALE = 1, MAX_SCALE = 4, DEFAULT_SCALE = 3;
    private const string SCALE_OPTION = "--resolution-scale";
    private const float UNIT = 1, HALF = .5f, CORNER_RATIO = .15f;
    private const int MAX_RADIUS = 16;

    private static readonly Rect TOP = new(0, 0, 400, 240), BOTTOM = new(0, 0, 320, 240);
    private static readonly Layer BACKDROP = new(false, TOP, new(0, 0, 1280, 720), Style.Backdrop);
    private static readonly Layer WIDE = new(false, TOP, new(0, 0, 1280, 720));
    internal static readonly Layer[] UPPER = [new(false, TOP, TOP)];
    internal static readonly Layer[] LOWER = [new(true, BOTTOM, BOTTOM)];
    private static readonly Layer[] SIDE = [
        new(false, TOP, new(0, 72, 960, 576)), new(true, BOTTOM, new(960, 240, 320, 240))];
    private static readonly Layer[] INSET = [
        BACKDROP, new(false, TOP, new(40, 0, 1200, 720)), new(true, BOTTOM, new(916, 448, 320, 240), Style.Card)];
    private static readonly Layer[] EXPANDED = [BACKDROP, new(true, BOTTOM, new(160, 0, 960, 720))];
    private static readonly Layer[] MENU = [BACKDROP, new(true, BOTTOM, new(224, 48, 832, 624), Style.Card)];
    private static readonly Layer[] ADVENTURE = [BACKDROP, new(false, TOP, new(16, 120, 800, 480), Style.Card),
        new(true, BOTTOM, new(832, 198, 432, 324), Style.Card)];
    private static readonly Layer PANORAMA = new(false, TOP, new(40, 0, 1200, 720));
    private static readonly Layer[] TRANSITION = [BACKDROP, PANORAMA];
    private static readonly Layer[] CRYSTAL_MAP = [BACKDROP, PANORAMA, new(true, BOTTOM, new(808, 360, 448, 336))];
    private static readonly Layer[] FIRE_MAP = [BACKDROP, PANORAMA, new(true, BOTTOM, new(24, 360, 448, 336))];
    private static readonly Layer[] ISLANDS = [
        BACKDROP, new(true, BOTTOM, new(24, 18, 912, 684)),
        new(false, new(300, 0, 100, 40), new(1032, 18, 150, 60), Style.Tile),
        new(false, new(57, 51, 283, 58), new(957, 90, 300, 62), Style.Tile),
        new(false, new(58, 119, 88, 103), new(1038, 174, 138, 161), Style.Tile),
        new(false, new(155, 119, 88, 103), new(1038, 352, 138, 161), Style.Tile),
        new(false, new(252, 119, 88, 103), new(1038, 530, 138, 161), Style.Tile)];
    private static readonly Layer[] LOADING = [BACKDROP, new(true, BOTTOM, new(200, 30, 880, 660))];
    private static readonly Layer[] STAGE_ONLY = [WIDE];
    private static readonly Layer[] SLINGSHOT = [WIDE, new(true, BOTTOM, new(808, 360, 448, 336), Style.Card)];
    private static readonly Rect HINT_STRIP = new(24, 528, 622, 168);
    private static readonly Layer HINT_DETAIL = new(true, BOTTOM, new(184, 234, 448, 336));
    private static readonly Layer[] HINT_FALLBACK = [WIDE, new(true, BOTTOM, new(24, 456, 320, 240))];
    private static Layer[] _brief = [], _detail = [];
    private static readonly Layer[] MOVIE = [
        new(false, TOP, new(40, 0, 1200, 720)), new(true, new(0, 0, 320, 96), new(256, 470, 768, 230), Style.Subtitle)];
    private static readonly Layer[] CRYSTAL = [
        WIDE,
        new(true, new(0, 0, 80, 164), new(26, 562, 64, 131), Style.Round),
        new(true, new(80, 0, 80, 164), new(96, 562, 64, 131), Style.Round),
        new(true, new(160, 0, 80, 164), new(166, 562, 64, 131), Style.Round),
        new(true, new(240, 0, 80, 164), new(236, 562, 64, 131), Style.Round),
        new(true, new(0, 179, 78, 61), new(1034, 610, 105, 82), Style.Card),
        new(true, new(242, 179, 78, 61), new(1149, 610, 105, 82), Style.Card)];
    private static readonly Layer[] FIRE = [
        WIDE,
        new(true, new(86, 2, 148, 148), new(24, 582, 114, 114), Style.Round),
        new(true, new(10, 86, 74, 74), new(148, 630, 66, 66), Style.Round),
        new(true, new(72, 152, 74, 74), new(222, 630, 66, 66), Style.Round),
        new(true, new(174, 152, 74, 74), new(296, 630, 66, 66), Style.Round),
        new(true, new(235, 86, 74, 74), new(370, 630, 66, 66), Style.Round),
        new(true, new(0, 0, 76, 77), new(1062, 604, 90, 92), Style.Card),
        new(true, new(244, 0, 76, 77), new(1164, 604, 90, 92), Style.Card),
        new(true, new(0, 191, 70, 49), new(1062, 534, 90, 63), Style.Card),
        new(true, new(250, 191, 70, 49), new(1164, 534, 90, 63), Style.Card)];

    internal static volatile ScreenMode Mode = ScreenLayout.FromArguments(OperatingSystem.IsIOS() ? ScreenMode.Single : ScreenMode.SideBySide);
    internal static readonly int RESOLUTION = _ReadScale();
    private static int _ReadScale()
    {
        var args = GameLaunch.Arguments;
        int i = Array.IndexOf(args, SCALE_OPTION);
        return i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out var scale) && scale is >= MIN_SCALE and <= MAX_SCALE
            ? scale : DEFAULT_SCALE;
    }
    internal static volatile bool Expand;
    internal static bool FireAndIce;
    private static volatile Layer[] _scene = ADVENTURE;
    private static long _lastMovie = NO_SCENE, _lastLevel = NO_SCENE, _lastMenu = NO_SCENE, _lastMap = NO_SCENE;
    internal static void MovieFrame(long frame) => Interlocked.Exchange(ref _lastMovie, frame);
    internal static bool Widen => (Mode == ScreenMode.Single || FillStage) && _scene[0] == WIDE;
    private static int _visible = NO_MASK;
    private static Layer[] _hud = [];
    internal static Layer[] Current => Expand ? EXPANDED : Mode switch
    {
        ScreenMode.Inset => INSET,
        ScreenMode.SideBySide => SIDE,
        ScreenMode.Windows or ScreenMode.DualFullscreen => UPPER,
        _ => _scene
    };

    private static int _Samples(int length, int step) => (length + step - 1) / step;

    internal static int Count(uint[] pixels, int stride, Rect r, Func<uint, bool> test, int step = SAMPLE_STEP)
    {
        var rows = new SampleRows(pixels, stride, r, test, step);
        PixelTraversal.Apply(ref rows, FIRST_SAMPLE, _Samples(r.H, step));
        return rows.Count;
    }

    private static bool _Wood(uint p) => _Red(p) > WOOD_RED && _Green(p) < WOOD_GREEN && _BlueChannel(p) < WOOD_BLUE;

    private static readonly Rect SIGN = new(0, 0, 320, 46);
    private static readonly Rect COG = new(126, 4, 26, 26);
    private static readonly Rect SHARD = new(40, 0, 34, 32);
    private static readonly Rect TITLE_GOLD = new(96, 24, 206, 84);
    private static readonly Rect TITLE_RED = new(35, 104, 330, 55);
    private static readonly Rect TIMER = new(180, 0, 40, 17);
    private static readonly Rect RING = new(5, 2, 35, 35);
    private static readonly Rect FIRE_LEFT = new(7, 3, 26, 26);
    private static readonly Rect FIRE_RIGHT = new(287, 3, 26, 26);
    private static readonly Rect CRYSTAL_RIGHT = new(246, 180, 74, 60);
    private static readonly Rect CRYSTAL_LEFT = new(0, 180, 74, 60);
    private static readonly Rect EXIT = new(260, 184, 60, 56);
    private static readonly Rect BUBBLE = new(106, 90, 156, 68);
    private static readonly Rect HINT_TEXT = new(80, 66, 176, 104);
    private static readonly Rect HINT_PANEL = new(70, 66, 196, 112);
    private static readonly Rect HEADER = new(0, 0, 320, 40);
    private static readonly Rect TIP = new(0, 176, 320, 64);
    private static readonly Rect HEADING = new(12, 8, 296, 26);
    private static readonly Rect SKY = new(0, 0, 300, 48);
    private static readonly Rect ISLAND_NAME = new(56, 48, 288, 64);

    private static bool _CrystalOverworld(uint[] top)
    {
        var cog = COG;
        return Count(top, TOP.W, cog, static p =>
                   _Red(p) < COG_RED && _BlueChannel(p) > COG_BLUE && _Green(p) > COG_GREEN) >= COG_COLOR_PIXELS &&
               Count(top, TOP.W, cog, static p => Mask(p, WHITE_MASK) == WHITE_MASK) >= COG_WHITE_PIXELS &&
               Count(top, TOP.W, SHARD, static p =>
                   _Red(p) > SHARD_RED && _BlueChannel(p) > SHARD_BLUE && _Green(p) < SHARD_GREEN) >= SHARD_PIXELS;
    }

    private static bool _Gold(uint p) => _Red(p) > GOLD_RED && _Green(p) > GOLD_GREEN && _BlueChannel(p) < GOLD_BLUE;
    private static bool _Blue(uint p) => _BlueChannel(p) > BUTTON_BLUE && _Red(p) < BUTTON_RED;
    private static bool _White(uint p) => _BlueChannel(p) > TIMER_LIGHT && _Green(p) > TIMER_LIGHT && _Red(p) > TIMER_LIGHT;
    private static uint _Red(uint p) => Extract(p, RED_SHIFT, CHANNEL_MASK);
    private static uint _Green(uint p) => Extract(p, GREEN_SHIFT, CHANNEL_MASK);
    private static uint _BlueChannel(uint p) => Mask(p, CHANNEL_MASK);
    private const int GOLD_RED = 175, GOLD_GREEN = 119, GOLD_BLUE = 105, BUTTON_BLUE = 130, BUTTON_RED = 124;
    private const int TIMER_LIGHT = 175;

    internal static void Observe(uint[] top, uint[] bottom, long frame)
    {
        if (frame - Interlocked.Read(ref _lastMovie) < MOVIE_LINGER)
        {
            _scene = MOVIE;
            return;
        }

        if (!FireAndIce && _CrystalOverworld(top))
        {
            _lastMap = frame;
            _lastLevel = _lastMenu = NO_SCENE;
            bool content = Count(bottom, BOTTOM.W, BOTTOM, static p =>
                _Red(p) > MAP_RED || _BlueChannel(p) > MAP_BLUE || _Green(p) > MAP_GREEN, COARSE) >= MAP_PIXELS;
            _scene = content ? CRYSTAL_MAP : TRANSITION;
            return;
        }

        bool playing = _scene[0] == WIDE;
        if (!playing && _TitleVisible(top, frame))
        {
            _scene = MENU;
            return;
        }

        _ObserveGameplay(top, bottom, frame, playing);
    }

    private static void _ObserveGameplay(uint[] top, uint[] bottom, long frame, bool playing)
    {
        bool stage = _StageVisible(top);
        int sign = playing ? EMPTY : Count(bottom, BOTTOM.W, SIGN, _Wood, COARSE);
        bool controls = _ControlsVisible(bottom);
        if (stage && (playing || (controls && sign < SIGN_THRESHOLD))) _lastLevel = frame;
        if (frame - _lastLevel <= STAGE_LINGER)
        {
            if (stage) _scene = _Stage(bottom, controls);
            return;
        }

        _UpdateMap(top, bottom, frame, playing, sign, controls);
    }

    private static void _UpdateMap(uint[] top, uint[] bottom, long frame, bool playing, int sign, bool controls)
    {
        var next = _MapOrLoading(top, bottom, sign, controls);
        if (next != ADVENTURE)
            _lastMap = frame;
        else if (!playing && frame - _lastMap <= MAP_LINGER)
            next = TRANSITION;
        _scene = next;
    }

    private static bool _TitleVisible(uint[] top, long frame)
    {
        if (Count(top, TOP.W, TITLE_GOLD, _Gold) > TITLE_GOLD_PIXELS &&
            Count(top, TOP.W, TITLE_RED, static p =>
                _Red(p) > TITLE_RED_MIN && _Green(p) < TITLE_GREEN_MAX && _BlueChannel(p) < TITLE_BLUE_MAX) > TITLE_RED_PIXELS)
            _lastMenu = frame;
        return frame - _lastMenu <= MENU_LINGER;
    }

    private static bool _StageVisible(uint[] top)
    {
        var timer = Count(top, TOP.W, TIMER, _White);
        return timer is >= TIMER_MIN and < TIMER_MAX && Count(top, TOP.W, RING, _Gold) > RING_MIN;
    }

    private static bool _ControlsVisible(uint[] bottom) =>
        FireAndIce
            ? Count(bottom, BOTTOM.W, FIRE_LEFT, _Blue) > FIRE_BUTTON_MIN && Count(bottom, BOTTOM.W, FIRE_RIGHT, _Blue) > FIRE_BUTTON_MIN
            : Count(bottom, BOTTOM.W, CRYSTAL_RIGHT, _Blue) > CRYSTAL_RIGHT_MIN &&
              Count(bottom, BOTTOM.W, CRYSTAL_LEFT, _Blue) > CRYSTAL_LEFT_MIN;

    private static Layer[] _Stage(uint[] bottom, bool controls)
    {
        if (!FireAndIce && !controls && _SlingshotVisible(bottom)) return SLINGSHOT;

        if (!FireAndIce && Count(bottom, BOTTOM.W, EXIT, _Blue) > EXIT_BLUE_MIN &&
            Count(bottom, BOTTOM.W, BUBBLE, static p =>
                _Red(p) > BUBBLE_RED && _Green(p) > BUBBLE_GREEN && _BlueChannel(p) > BUBBLE_BLUE &&
                _Red(p) > _BlueChannel(p) + BUBBLE_WARMTH, COARSE) > BUBBLE_PIXELS)
            return _Hint(bottom);

        if (!controls)
        {
            bool text = FireAndIce && Count(bottom, BOTTOM.W, HINT_TEXT, _White) >= TEXT_PIXELS &&
                Count(bottom, BOTTOM.W, HINT_PANEL, static p => !HasAny(p, DARK_MASK), COARSE) > PANEL_PIXELS;
            return text ? _Hint(bottom) : STAGE_ONLY;
        }

        return _Portraits(bottom);
    }

    private static Layer[] _Portraits(uint[] bottom)
    {
        var layers = FireAndIce ? FIRE : CRYSTAL;
        int slots = FireAndIce ? FIRE_SLOTS : CRYSTAL_SLOTS;
        var portraits = new PortraitMask(bottom, layers);
        PixelTraversal.Apply(ref portraits, FIRST_SLOT, slots);
        int mask = portraits.Value;
        if (_visible == mask) return _hud;

        _visible = mask;
        List<Layer> hud = [WIDE];
        var packing = new PortraitPacking(layers, mask, hud);
        PixelTraversal.Apply(ref packing, FIRST_SLOT, slots);
        _hud = [.. hud, .. layers[(slots + 1)..]];
        return _hud;
    }

    private static Layer[] _MapOrLoading(uint[] top, uint[] bottom, int sign, bool controls)
    {
        static int Samples(uint[] pixels, int stride, Rect r, Func<uint, bool> test) => Count(pixels, stride, r, test, COARSE);
        static bool Dark(uint p) => !HasAny(p, WHITE_MASK);
        static bool Cloud(uint p) => Mask(p, WHITE_MASK) == WHITE_MASK;
        int header = Samples(bottom, BOTTOM.W, HEADER, Dark);
        if (header > DARK_HEADER && Samples(bottom, BOTTOM.W, TIP, Dark) > DARK_TIP &&
            Samples(bottom, BOTTOM.W, HEADING, static p =>
                _Red(p) > LOADING_RED && _Green(p) > LOADING_GREEN && _BlueChannel(p) < LOADING_BLUE) >= HEADING_PIXELS)
            return LOADING;

        if (FireAndIce && Samples(top, TOP.W, SKY, Cloud) > SKY_PIXELS &&
            Samples(top, TOP.W, ISLAND_NAME, static p =>
                _BlueChannel(p) > ISLAND_BLUE && _Red(p) < ISLAND_RED) > ISLAND_PIXELS)
            return ISLANDS;

        if (sign >= SIGN_THRESHOLD)
            return FireAndIce ? FIRE_MAP : CRYSTAL_MAP;

        if (Samples(bottom, BOTTOM.W, BOTTOM, Cloud) < CLOUD_MIN || (FireAndIce && controls))
            return TRANSITION;

        return ADVENTURE;
    }

    internal static (float X, float Y, float Scale) Fit(int width, int height, Layer[] layers) =>
        _Fill(layers)
            ? ScreenLayout.Fit(width, height, ViewWidth, ScreenLayout.CANVAS_HEIGHT)
            : layers == UPPER
                ? ScreenLayout.Fit(width, height, TOP.W, TOP.H)
                : layers == LOWER
                    ? ScreenLayout.Fit(width, height, BOTTOM.W, BOTTOM.H)
                    : ScreenLayout.Fit(width, height);

    internal static bool Map(float x, float y, out ushort tx, out ushort ty, bool lower = false)
    {
        var layers = lower ? LOWER : Current;
        var mapper = new TouchMapper(x, y, layers);
        PixelTraversal.Apply(ref mapper, FIRST_SAMPLE, layers.Length);
        tx = mapper.X;
        ty = mapper.Y;
        return mapper.Hit;
    }
}
