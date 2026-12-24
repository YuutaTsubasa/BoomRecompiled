using Boom.Remake.Assets;
using SDL;
using static SDL.SDL3;

namespace Boom.Remake.Display;

internal static unsafe class SoftwareCanvas
{
    internal delegate void Paint(SDL_Renderer* renderer);
    private const int PIXEL = sizeof(uint);

    public static SurfaceMap Create(int width, int height) => new(width, height, new byte[checked(width * height * PIXEL)]);

    public static void Draw(SurfaceMap map, Paint paint)
    {
        fixed (byte* pixels = map.Rgba)
        {
            var surface = SDL_CreateSurfaceFrom(map.Width, map.Height, SDL_PixelFormat.SDL_PIXELFORMAT_ABGR8888, (nint)pixels, map.Width * PIXEL);
            if (surface == null)
                throw new IOException(SDL_GetError());
            try
            {
                var ink = SDL_CreateSoftwareRenderer(surface);
                if (ink == null)
                    throw new IOException(SDL_GetError());
                try
                {
                    paint(ink);
                    if (!SDL_FlushRenderer(ink))
                        throw new IOException(SDL_GetError());
                }
                finally { SDL_DestroyRenderer(ink); }
            }
            finally { SDL_DestroySurface(surface); }
        }
    }
}
