using SDL;
using System.Text.Json;
using static SDL.SDL3;

namespace Boom;

internal static unsafe partial class MenuPanel
{
    private readonly record struct Metrics(int Em, int Cell, int Columns, int Pad, int Baseline, string Letters, float[] Advance);
    private const int RED = 16, GREEN = 8, BYTE_MASK = 255, OPAQUE = 255, TEXTURE_COUNT = 1, LEVELS = 1, ORIGIN = 0;
    private const int SEMIBOLD = 0, BOLD = 1, HALVES = 2;
    private const string TITLE = "Recompiled Settings";
    private const string ATLAS = "Boom.UiFont.png", DATA = "Boom.UiFont.json";
    private static readonly object GATE = new();
    private static SDL_Surface* _surface;
    private static SDL_Renderer* _renderer;
    private static SDL_Texture* _font;
    private static Metrics _metrics;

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

    private static void _Soften(uint[] pixels, int width, int height)
    {
        const int samples = 32;
        IndexRange.Apply(height, y =>
        {
            int start = y * width;
            uint red = ORIGIN, green = ORIGIN, blue = ORIGIN;
            IndexRange.Apply(samples, x =>
            {
                var color = pixels[start + x * width / samples];
                red += _Red(color);
                green += _Green(color);
                blue += (byte)color;
            });
            var average = BitHelper.ShiftLeft(red / samples, RED) + BitHelper.ShiftLeft(green / samples, GREEN) + blue / samples;
            Array.Fill(pixels, average, start, width);
        });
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
}
