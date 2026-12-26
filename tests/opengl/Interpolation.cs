using Boom.Wiiu.Gpu;
using SDL;
using static SDL.SDL3;

namespace Boom;

internal static class TouchWindow
{
    internal static bool Visible => false;
}

internal static unsafe partial class GlInterpolation
{
    private const int W = 96, H = 64;

    private static uint _Pixel(int x, int y)
    {
        if (y < 8) return 0xff00ff00;

        var shade = x is >= 24 and < 72 ? 45 + (x * 37 + y * 19) % 125 : 0;
        return 0xff000000 | (uint)shade * 0x10101;
    }

    private static void _Frame(uint texture, int shift, bool cut = false)
    {
        var data = Enumerable.Range(0, W * H).Select(i => cut ? uint.MaxValue : _Pixel(i % W - shift, i / W)).ToArray();
        fixed (uint* p = data) Gl.TextureSubImage2D(texture, 0, 0, 0, W, H, Gl.RGBA, Gl.UNSIGNED_BYTE, p);
    }

    private static void _Check(float phase, int shift, bool cut = false)
    {
        _Compute(phase);
        const uint textureUpdate = 0x100;
        _barrier(textureUpdate);
        var data = new uint[W * H];
        fixed (uint* p = data) Gl.GetTextureImage(_generated, 0, Gl.RGBA, Gl.UNSIGNED_BYTE, data.Length * sizeof(uint), p);
        if (Gl.GetError() != 0) throw new Exception("OpenGL error");

        if (cut)
        {
            if (data.Any(x => x != uint.MaxValue)) throw new Exception("Blended scene cut");

            return;
        }

        if (data.Take(W * 8).Any(x => x != _Pixel(0, 0))) throw new Exception("HUD changed");

        int matches = Enumerable.Range(16, 32).Sum(y => Enumerable.Range(36, 24)
            .Count(x => data[y * W + x] == _Pixel(x - shift, y)));
        Console.WriteLine($"Phase {phase} matched {matches} of 768 shifted pixels.");
        if (matches < 32 * 24 * .9) throw new Exception("Motion mismatch");
    }

    internal static void Main()
    {
        if (!SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO)) throw new Exception(SDL_GetError());

        SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_CONTEXT_MAJOR_VERSION, 4);
        SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_CONTEXT_MINOR_VERSION, 5);
        var flags = SDL_WindowFlags.SDL_WINDOW_HIDDEN | SDL_WindowFlags.SDL_WINDOW_OPENGL;
        var window = SDL_CreateWindow("Interpolation", W, H, flags);
        var context = SDL_GL_CreateContext(window);
        if (context == null) throw new Exception(SDL_GetError());

        try
        {
            Gl.Load();
            _Init();
            _Resize(W, H);
            _Frame(_previous, 0);
            _Frame(_current, 8);
            _Check(.25f, 2);
            _Check(.5f, 4);
            _Check(.75f, 6);
            _Frame(_current, 0, true);
            _matched = false;
            _Check(.5f, 0, true);
            _Resize(H, W);
            Console.WriteLine("PASS motion, HUD, cut and resize");
        }
        finally
        {
            SDL_GL_DestroyContext(context);
            SDL_DestroyWindow(window);
            SDL_Quit();
        }
    }
}
