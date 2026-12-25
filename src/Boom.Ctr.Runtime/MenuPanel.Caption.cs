using static SDL.SDL3;

namespace Boom;

internal static unsafe partial class MenuPanel
{
    private const int W = 320, H = 31;

    internal static uint[] Caption(int width, int height, bool fire)
    {
        const uint clear = 0x010101, outline = 0x000000, white = 0xffffff;
        const int baseline = 19, large = 18, small = 16, edge = 1;
        int size = fire ? small : large, face = fire ? SEMIBOLD : BOLD;
        lock (GATE)
        {
            if (_surface == null) _Init();
            _Box(ORIGIN, ORIGIN, width, height, clear);
            var x = width / HALVES;
            _Text(TITLE, x - edge, baseline, size, outline, face, true);
            _Text(TITLE, x + edge, baseline, size, outline, face, true);
            _Text(TITLE, x, baseline - edge, size, outline, face, true);
            _Text(TITLE, x, baseline + edge, size, outline, face, true);
            _Text(TITLE, x, baseline, size, white, face, true);
            SDL_RenderPresent(_renderer);
            var pixels = new uint[width * height];
            IndexRange.Apply(height, y => new ReadOnlySpan<uint>((uint*)_surface->pixels + y * W, width).CopyTo(pixels.AsSpan(y * width)));
            return pixels;
        }
    }
}
