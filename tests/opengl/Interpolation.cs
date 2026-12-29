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
    private const int W = 96, H = 64, HUD_HEIGHT = 8;
    private const uint HUD_COLOR = 0xff00ff00;

    private static uint _Pixel(int x, int y)
    {
        const int left = 24, right = 72;
        const int minShade = 45, shadeRange = 125, xSeed = 37, ySeed = 19;
        const uint black = 0xff000000, grayStep = 0x10101;
        if (y < HUD_HEIGHT) return HUD_COLOR;

        if (x is < left or >= right) return black;

        var shade = minShade + (x * xSeed + y * ySeed) % shadeRange;
        return black + (uint)shade * grayStep;
    }

    private static void _Frame(uint texture, int shift, bool cut = false)
    {
        var data = Enumerable.Range(ORIGIN, W * H).Select(i => cut ? uint.MaxValue : _Pixel(i % W - shift, i / W)).ToArray();
        fixed (uint* p = data) Gl.TextureSubImage2D(texture, LEVEL, ORIGIN, ORIGIN, W, H, Gl.RGBA, Gl.UNSIGNED_BYTE, p);
    }

    private static void _Check(float phase, int shift, bool cut = false)
    {
        const int pixelBytes = sizeof(uint);
        _Compute(phase);
        const uint textureUpdate = 0x100;
        _barrier(textureUpdate);
        var data = new uint[W * H];
        fixed (uint* p = data) Gl.GetTextureImage(_generated, LEVEL, Gl.RGBA, Gl.UNSIGNED_BYTE, data.Length * pixelBytes, p);
        if (Gl.GetError() != 0) throw new Exception("OpenGL error");

        if (cut)
        {
            if (data.Any(x => x != uint.MaxValue)) throw new Exception("Blended scene cut");

            return;
        }

        if (data.Take(W * HUD_HEIGHT).Any(x => x != HUD_COLOR)) throw new Exception("HUD changed");

        const int top = 16, rows = 32, left = 36, columns = 24, sampleCount = rows * columns;
        const double requiredFraction = .9;
        int matches = Enumerable.Range(top, rows).Sum(y => Enumerable.Range(left, columns)
            .Count(x => data[y * W + x] == _Pixel(x - shift, y)));
        Console.WriteLine($"Phase {phase} matched {matches} of {sampleCount} shifted pixels.");
        if (matches < sampleCount * requiredFraction) throw new Exception("Motion mismatch");
    }

    internal static void Main()
    {
        if (!SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO)) throw new Exception(SDL_GetError());

        const int major = 4, minor = 5;
        const string title = "Interpolation";
        SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_CONTEXT_MAJOR_VERSION, major);
        SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_CONTEXT_MINOR_VERSION, minor);
        var flags = BitHelper.Combine(SDL_WindowFlags.SDL_WINDOW_HIDDEN, SDL_WindowFlags.SDL_WINDOW_OPENGL);
        var window = SDL_CreateWindow(title, W, H, flags);
        var context = SDL_GL_CreateContext(window);
        if (context == null) throw new Exception(SDL_GetError());

        try
        {
            Gl.Load();
            _Init();
            _Resize(W, H);
            const int stationary = 0, displacement = 8;
            const float quarter = .25f, half = .5f, threeQuarters = .75f;
            _Frame(_previous, stationary);
            _Frame(_current, displacement);
            _Check(quarter, (int)(quarter * displacement));
            _Check(half, (int)(half * displacement));
            _Check(threeQuarters, (int)(threeQuarters * displacement));
            _Frame(_current, stationary, true);
            _matched = false;
            _Check(half, stationary, true);
            _Resize(H, W);
            var original = LiveOptions.Current;
            int[] rates = [VideoOptions.STANDARD, VideoOptions.HIGH, VideoOptions.NATIVE, VideoOptions.STANDARD];
            Array.ForEach(rates, rate =>
            {
                LiveOptions.Current = original with { Rate = rate };
                Tick(window, context);
                if (!Submit(window, W, H, stationary) || CLOCK.Rate != rate)
                    throw new InvalidOperationException("Failed to change interpolation rate.");

                Tick(window, context);
            });
            LiveOptions.Current = original;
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
