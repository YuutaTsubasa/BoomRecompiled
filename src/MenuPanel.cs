using Boom.Wiiu.Gpu;
using SDL;
using System.Text.Json;
using static SDL.SDL3;

namespace Boom;

internal static unsafe partial class MenuPanel
{
    private enum Art { Hidden, Settings, Button }
    private readonly record struct Metrics(int Em, int Cell, int Columns, int Pad, int Baseline, string Letters, float[] Advance);
    private const int W = GameMenu.WIDTH, H = GameMenu.HEIGHT;
    private const uint INK = 0x081933, ROW = 0x142e51, CYAN = 0x54deff, GOLD = 0xffde49,
        PAPER = 0xfffaf0, MUTED = 0xb8d1ed, ALERT = 0xff836d;
    private const int RED = 16, GREEN = 8, BYTE_MASK = 255, OPAQUE = 255, TEXTURE_COUNT = 1, LEVELS = 1, ORIGIN = 0;
    private const int SEMIBOLD = 0, BOLD = 1, HALVES = 2, STRIPE = 6;
    private const int TITLE_Y = 69, TITLE_SIZE = 42;
    private const int CENTER = W / HALVES;
    private const int LABEL_X = 42, BASELINE = 35, LABEL_SIZE = 23, VALUE_SIZE = 21;
    private const int LEFT_X = 290, VALUE_X = 423, RIGHT_X = 546;
    private const int HELP_Y = 491, HELP_SIZE = 18, SHORTCUT_Y = 526, SHORTCUT_SIZE = 19;
    private const string TITLE = "Recompiled Settings", BACK = "Back to pause menu", LEFT = "<", RIGHT = ">";
    private const string RESUME = "Resume", LAYOUT = "Screen layout", TOUCH = "Zoom touch screen", PAD = "Enlarge GamePad";
    private const string ON = "On", OFF = "Off", VOLUME = "Volume", ZONE = "Stick dead zone", PERCENT = "{0}%";
    private const string WARNING = "Leave without saving?   Confirm to exit", RETURN = "Return to launcher", EXIT = "Exit game";
    private const string CANCEL = "Esc / B   Cancel", HELP = "Arrows / D-pad   Move & adjust      Enter / A   Select";
    private const string SHORTCUT = "F1   /   L3 + R3     Back";
    private const string ATLAS = "Boom.UiFont.png", DATA = "Boom.UiFont.json";
    private static readonly object GATE = new();
    private static SDL_Surface* _surface;
    private static SDL_Renderer* _renderer;
    private static SDL_Texture* _font;
    private static Metrics _metrics;
    private static uint _texture;
    private static volatile Art _visible;
    private static bool _dirty;

    private static Stream _Resource(string name) => typeof(MenuPanel).Assembly.GetManifestResourceStream(name)!;

    private static void _Init()
    {
        using var json = _Resource(DATA);
        _metrics = JsonSerializer.Deserialize<Metrics>(json)!;
        _surface = SDL_CreateSurface(W, H, SDL_PixelFormat.SDL_PIXELFORMAT_ARGB8888);
        _renderer = SDL_CreateSoftwareRenderer(_surface);
        using var png = _Resource(ATLAS);
        var bytes = new byte[png.Length];
        png.ReadExactly(bytes);
        fixed (byte* p = bytes)
        {
            var image = SDL_LoadPNG_IO(SDL_IOFromConstMem((nint)p, (nuint)bytes.Length), true);
            _font = SDL_CreateTextureFromSurface(_renderer, image);
            SDL_DestroySurface(image);
        }

        if (_font == null) throw new InvalidOperationException(SDL_GetError());

        SDL_SetTextureScaleMode(_font, SDL_ScaleMode.SDL_SCALEMODE_LINEAR);
    }

    private static byte _Red(uint c) => (byte)BitHelper.Extract(c, RED, BYTE_MASK);
    private static byte _Green(uint c) => (byte)BitHelper.Extract(c, GREEN, BYTE_MASK);

    private static void _Box(int x, int y, int w, int h, uint color)
    {
        var rect = new SDL_FRect { x = x, y = y, w = w, h = h };
        SDL_SetRenderDrawColor(_renderer, _Red(color), _Green(color), (byte)color, OPAQUE);
        SDL_RenderFillRect(_renderer, &rect);
    }

    private static void _Text(string text, float x, float y, float size, uint color, int face = SEMIBOLD, bool center = false)
    {
        var m = _metrics;
        var scale = size / m.Em;
        int Glyph(char c) => face * m.Letters.Length + m.Letters.IndexOf(c);
        if (center) x -= text.Sum(c => m.Advance[Glyph(c)]) * scale / HALVES;
        x -= m.Pad * scale;
        SDL_SetTextureColorMod(_font, _Red(color), _Green(color), (byte)color);
        Array.ForEach(text.ToCharArray(), c =>
        {
            var i = Glyph(c);
            var src = new SDL_FRect { x = i % m.Columns * m.Cell, y = i / m.Columns * m.Cell, w = m.Cell, h = m.Cell };
            var dst = new SDL_FRect { x = x, y = y - m.Baseline * scale, w = m.Cell * scale, h = m.Cell * scale };
            SDL_RenderTexture(_renderer, _font, &src, &dst);
            x += m.Advance[i] * scale;
        });
    }

    private static void _Item(GameMenu menu, MenuRow row, string name, string? value = null)
    {
        var selected = row == menu.Row;
        int y = GameMenu.FIRST + (int)row * GameMenu.STEP;
        uint accent = menu.Confirm ? ALERT : GOLD;
        _Box(GameMenu.INSET, y, W - GameMenu.INSET * HALVES, GameMenu.ROW_HEIGHT, selected ? accent : ROW);
        _Text(name, LABEL_X, y + BASELINE, LABEL_SIZE, selected ? INK : PAPER, selected ? BOLD : SEMIBOLD);
        if (value == null) return;

        var color = selected ? INK : CYAN;
        _Text(LEFT, LEFT_X, y + BASELINE, LABEL_SIZE, color);
        _Text(value, VALUE_X, y + BASELINE, VALUE_SIZE, color, SEMIBOLD, true);
        _Text(RIGHT, RIGHT_X, y + BASELINE, LABEL_SIZE, color);
    }

    private static void _Draw(GameMenu menu, bool handheld)
    {
        _Box(ORIGIN, ORIGIN, W, H, INK);
        var accent = handheld ? GOLD : CYAN;
        _Box(ORIGIN, ORIGIN, W, STRIPE, accent);
        _Text(TITLE, CENTER, TITLE_Y, TITLE_SIZE, accent, BOLD, true);
        _Item(menu, MenuRow.Resume, GameOverlay.NativePause ? BACK : RESUME);
        _Item(menu, MenuRow.Layout, LAYOUT, menu.Mode.Label());
        _Item(menu, MenuRow.Enlarge, handheld ? TOUCH : PAD, menu.Expanded ? ON : OFF);
        _Item(menu, MenuRow.Volume, VOLUME, string.Format(PERCENT, menu.Volume));
        _Item(menu, MenuRow.DeadZone, ZONE, string.Format(PERCENT, menu.Zone));
        var leave = MenuStartup.Launched ? RETURN : EXIT;
        _Item(menu, MenuRow.Leave, menu.Confirm ? WARNING : leave);
        _Text(menu.Confirm ? CANCEL : HELP, CENTER, HELP_Y, HELP_SIZE, MUTED, SEMIBOLD, true);
        _Text(SHORTCUT, CENTER, SHORTCUT_Y, SHORTCUT_SIZE, CYAN, BOLD, true);
    }

    internal static void Hide() => _visible = Art.Hidden;

    internal static void Update(GameMenu menu, bool handheld)
    {
        lock (GATE)
        {
            if (_surface == null) _Init();
            _Draw(menu, handheld);
            SDL_RenderPresent(_renderer);
            _dirty = true;
            _visible = Art.Settings;
        }
    }

    internal static uint Texture(bool sampled)
    {
        if (_visible == Art.Hidden) return ORIGIN;

        lock (GATE)
        {
            if (_visible == Art.Hidden) return ORIGIN;

            if (_texture == ORIGIN)
            {
                uint texture;
                Gl.CreateTextures(Gl.TEXTURE_2D, TEXTURE_COUNT, &texture);
                Gl.TextureStorage2D(texture, LEVELS, Gl.RGBA8, W, H);
                if (sampled)
                {
                    Gl.TextureParameteri(texture, Gl.TEXTURE_MIN_FILTER, (int)Gl.LINEAR);
                    Gl.TextureParameteri(texture, Gl.TEXTURE_MAG_FILTER, (int)Gl.LINEAR);
                }

                _texture = texture;
            }

            if (_dirty) Gl.TextureSubImage2D(_texture, ORIGIN, ORIGIN, ORIGIN, W, H, Gl.BGRA, Gl.UNSIGNED_BYTE, (void*)_surface->pixels);
            _dirty = false;
            return _texture;
        }
    }
}
