using System.Diagnostics;
using Boom.Wiiu.Gpu;
using SDL;
using static SDL.SDL3;

namespace Boom;

internal static unsafe partial class GlInterpolation
{
    private const uint COMPUTE = 0x91B9, PROGRAM = 0x8B8D, READ = 0x88B8, WRITE = 0x88B9;
    private const uint IMAGE_BARRIER = 0x20, BLIT_BARRIER = 0x400, DEFAULT = 0;
    private const uint OLD = 0, CURRENT = 1, FLOW = 2, RESULT = 3;
    private const int BLOCK = 8, SINGLE = 1, ORIGIN = 0, LEVEL = 0, PHASE = 0;
    private const float END = 1;
    private static readonly FramePacer CLOCK = new(VideoOptions.TargetFps);
    private static SDL_Window* _output;
    private static int _width, _height, _source;
    private static uint _match, _warp, _previous, _current, _field, _generated, _fbo;
    private static bool _matched, _failed;
    private static delegate* unmanaged<uint, uint, int, byte, int, uint, uint, void> _image;
    private static delegate* unmanaged<uint, uint, uint, void> _dispatch;
    private static delegate* unmanaged<uint, void> _barrier;
    private static delegate* unmanaged<uint, int*, void> _get;
    private static delegate* unmanaged<uint, byte> _enabled;

    private static uint _Program(string code)
    {
        var shader = Gl.Compile(COMPUTE, code, out var log);
        if (shader == 0) throw new InvalidOperationException(log);

        var program = Gl.CreateProgram();
        Gl.AttachShader(program, shader);
        Gl.LinkProgram(program);
        Gl.DeleteShader(shader);
        int linked;
        Gl.GetProgramiv(program, Gl.LINK_STATUS, &linked);
        if (linked == 0) throw new InvalidOperationException("Cannot link motion shader.");

        return program;
    }

    private const string BIND_IMAGE_TEXTURE_NAME = "glBindImageTexture";
    private const string DISPATCH_COMPUTE_NAME = "glDispatchCompute";
    private const string MEMORY_BARRIER_NAME = "glMemoryBarrier";
    private const string GET_INTEGERV_NAME = "glGetIntegerv";
    private const string IS_ENABLED_NAME = "glIsEnabled";
    private static void _Init()
    {
        _image = (delegate* unmanaged<uint, uint, int, byte, int, uint, uint, void>)SDL_GL_GetProcAddress(BIND_IMAGE_TEXTURE_NAME);
        _dispatch = (delegate* unmanaged<uint, uint, uint, void>)SDL_GL_GetProcAddress(DISPATCH_COMPUTE_NAME);
        _barrier = (delegate* unmanaged<uint, void>)SDL_GL_GetProcAddress(MEMORY_BARRIER_NAME);
        _get = (delegate* unmanaged<uint, int*, void>)SDL_GL_GetProcAddress(GET_INTEGERV_NAME);
        _enabled = (delegate* unmanaged<uint, byte>)SDL_GL_GetProcAddress(IS_ENABLED_NAME);
        if (_image == null || _dispatch == null || _barrier == null || _get == null || _enabled == null)
            throw new InvalidOperationException("Missing OpenGL compute support.");

        _match = _Program(MotionShaders.MATCH);
        _warp = _Program(MotionShaders.WARP);
        uint fbo;
        Gl.CreateFramebuffers(SINGLE, &fbo);
        _fbo = fbo;
    }

    private static int _Blocks(int n) => (n + BLOCK - SINGLE) / BLOCK;

    private static uint _Replace(uint old, uint format, int w, int h)
    {
        if (old != 0) Gl.DeleteTextures(SINGLE, &old);
        uint texture;
        Gl.CreateTextures(Gl.TEXTURE_2D, SINGLE, &texture);
        Gl.TextureStorage2D(texture, SINGLE, format, w, h);
        return texture;
    }

    private static void _Resize(int w, int h)
    {
        _width = w;
        _height = h;
        _previous = _Replace(_previous, Gl.RGBA8, w, h);
        _current = _Replace(_current, Gl.RGBA8, w, h);
        _generated = _Replace(_generated, Gl.RGBA8, w, h);
        _field = _Replace(_field, Gl.RGBA16F, _Blocks(w) + SINGLE, _Blocks(h));
        CLOCK.Reset();
    }

    private static void _Blit(uint texture, bool capture)
    {
        var clip = _enabled(Gl.SCISSOR_TEST) != 0;
        var srgb = _enabled(Gl.FRAMEBUFFER_SRGB) != 0;
        if (clip) Gl.Disable(Gl.SCISSOR_TEST);
        if (srgb) Gl.Disable(Gl.FRAMEBUFFER_SRGB);
        Gl.NamedFramebufferTexture(_fbo, Gl.COLOR_ATTACHMENT0, texture, LEVEL);
        Gl.BlitNamedFramebuffer(capture ? DEFAULT : _fbo, capture ? _fbo : DEFAULT,
            ORIGIN, ORIGIN, _width, _height, ORIGIN, ORIGIN, _width, _height, Gl.COLOR_BUFFER_BIT, Gl.NEAREST);
        if (srgb) Gl.Enable(Gl.FRAMEBUFFER_SRGB);
        if (!clip) return;

        Gl.Enable(Gl.SCISSOR_TEST);
    }

    internal static bool Submit(SDL_Window* window, int width, int height, int source)
    {
        CLOCK.SetRate(VideoOptions.TargetFps);
        if (_failed || CLOCK.Rate == VideoOptions.NATIVE || width <= 0 || height <= 0 || !_Ready())
            return FrameRate.Game.Presented(SDL_GL_SwapWindow(window));

        if (_output != window || _source != source) CLOCK.Reset();
        if (width != _width || height != _height) _Resize(width, height);
        _output = window;
        _source = source;
        (_previous, _current) = (_current, _previous);
        _Blit(_current, capture: true);
        _matched = false;
        CLOCK.Push(Stopwatch.GetTimestamp());
        return true;
    }

    private static bool _Ready()
    {
        if (_match != 0) return true;

        try { _Init(); }
        catch (InvalidOperationException error)
        {
            Console.Error.WriteLine($"[interpolation] {error.Message} Using native presentation.");
            _failed = true;
            return false;
        }

        return true;
    }

    private static void _Compute(float phase)
    {
        int previousProgram;
        _get(PROGRAM, &previousProgram);
        _image(OLD, _previous, LEVEL, ORIGIN, LEVEL, READ, Gl.RGBA8);
        _image(CURRENT, _current, LEVEL, ORIGIN, LEVEL, READ, Gl.RGBA8);
        var x = _Blocks(_width);
        var y = _Blocks(_height);
        if (!_matched)
        {
            Gl.UseProgram(_match);
            _image(FLOW, _field, LEVEL, ORIGIN, LEVEL, WRITE, Gl.RGBA16F);
            _dispatch((uint)_Blocks(x + SINGLE), (uint)_Blocks(y), SINGLE);
            _barrier(IMAGE_BARRIER);
            _matched = true;
        }

        Gl.UseProgram(_warp);
        Gl.ProgramUniform1f(_warp, PHASE, phase);
        _image(FLOW, _field, LEVEL, ORIGIN, LEVEL, READ, Gl.RGBA16F);
        _image(RESULT, _generated, LEVEL, ORIGIN, LEVEL, WRITE, Gl.RGBA8);
        _dispatch((uint)x, (uint)y, SINGLE);
        _barrier(BLIT_BARRIER);
        Gl.UseProgram((uint)previousProgram);
    }

    internal static void Tick(SDL_Window* main, SDL_GLContextState* context)
    {
        CLOCK.SetRate(VideoOptions.TargetFps);
        if (!CLOCK.Due(Stopwatch.GetTimestamp(), out var phase)) return;

        bool other = _output != main;
        if (other && (!TouchWindow.Visible || !SDL_GL_MakeCurrent(_output, context))) return;

        try
        {
            if (phase < END) _Compute(phase);
            _Blit(phase < END ? _generated : _current, capture: false);
            FrameRate.Game.Presented(SDL_GL_SwapWindow(_output));
        }
        finally
        {
            if (other && !SDL_GL_MakeCurrent(main, context)) throw new InvalidOperationException(SDL_GetError());
        }
    }
}
