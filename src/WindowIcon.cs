using SDL;
using static SDL.SDL3;

namespace Boom.Launcher;

internal sealed class WindowIcon
{
    private readonly struct Draw(uint[] pixels, Func<int, int, uint> pixel) : IPixelVisitor
    {
        public void Visit(int i) => pixels[i] = pixel(i % SIDE, i / SIDE);
    }

    internal const string SETTING = "BOOM_WINDOW_ICON";
    internal const int SIDE = 64;
    private const int CENTER = SIDE / 2, FIRST = 0, RIM = 3;
    private const uint CLEAR = 0, GOLD = 0xffffc235, NAVY = 0xff102343, WHITE = 0xffffffff;
    internal readonly uint[] Pixels = new uint[SIDE * SIDE];

    internal static readonly WindowIcon LAUNCHER = _Badge(GOLD, "####." + "##..#" + "##..#" + "####." + "##..#" + "##..#" + "####.");
    internal static readonly WindowIcon SONIC = _Badge(0xff459cff, ".####" + "##..." + "##..." + ".###." + "...##" + "...##" + "####.");
    internal static readonly WindowIcon TAILS = _Badge(0xffffaa17, "#####" + "#####" + "..#.." + "..#.." + "..#.." + "..#.." + ".###.");
    internal static readonly WindowIcon KNUCKLES = _Badge(0xfffa4c48, "##..#" + "##.#." + "###.." + "###.." + "###.." + "##.#." + "##..#");
    internal static readonly WindowIcon AMY = _Badge(0xfff25997, ".###." + "##..#" + "##..#" + "#####" + "##..#" + "##..#" + "##..#");

    private static WindowIcon _Badge(uint color, string glyph)
    {
        const int cell = 6, columns = 5, left = 17, top = 11, slant = 5, height = 42;
        const char ink = '#';
        return Round((x, y) =>
        {
            var u = x - left + (y - CENTER) / slant;
            var v = y - top;
            if (u < FIRST || u >= columns * cell || v < FIRST || v >= height) return color;

            return glyph[v / cell * columns + u / cell] == ink ? NAVY : color;
        });
    }

    internal static WindowIcon Round(Func<int, int, uint> pixel)
    {
        const int outer = SIDE * SIDE, inner = (SIDE - RIM) * (SIDE - RIM);
        const int face = (SIDE - RIM * 2) * (SIDE - RIM * 2);
        var icon = new WindowIcon();
        var draw = new Draw(icon.Pixels, (x, y) =>
        {
            const int diameter = 2;
            int dx = x * diameter + 1 - SIDE, dy = y * diameter + 1 - SIDE;
            return (dx * dx + dy * dy) switch
            {
                >= outer => CLEAR,
                >= inner => NAVY,
                >= face => WHITE,
                _ => pixel(x, y)
            };
        });
        PixelTraversal.Apply(ref draw, FIRST, icon.Pixels.Length);
        return icon;
    }

    private static readonly bool HOST_SUPPORT = Environment.GetEnvironmentVariable(SETTING) == MenuPreview.VERSION;
    private static WindowIcon? _last;
    internal unsafe void Update(SDL_Window* window, bool embedded, MenuPipe? host)
    {
        if (_last == this) return;

        if (!embedded) Apply(window);
        else if (HOST_SUPPORT && host?.SendIcon(this) != true) return;

        _last = this;
    }

    internal unsafe void Apply(SDL_Window* window)
    {
        if (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS()) return;

        const int pitch = SIDE * sizeof(uint);
        fixed (uint* data = Pixels)
        {
            var surface = SDL_CreateSurfaceFrom(SIDE, SIDE, SDL_PixelFormat.SDL_PIXELFORMAT_ARGB8888, (nint)data, pitch);
            if (surface == null) return;

            try { SDL_SetWindowIcon(window, surface); }
            finally { SDL_DestroySurface(surface); }
        }
    }
}
