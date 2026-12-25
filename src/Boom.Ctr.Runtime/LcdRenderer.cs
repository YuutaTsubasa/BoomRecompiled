using static BitHelper;
using Boom.Wiiu.Gpu;

namespace Boom.Ctr;

internal static unsafe partial class LcdRenderer
{
    private readonly struct Composition(float x, float y, float s, int height, ScreenComposition.Layer[] layers) : IPixelVisitor
    {
        public void Visit(int index)
        {
            var layer = layers[index];
            var r = layer.Destination;
            int left = (int)(x + r.X * s), top = (int)(y + r.Y * s);
            int right = (int)(x + (r.X + r.W) * s), bottom = (int)(y + (r.Y + r.H) * s);
            Gl.Viewport(left, height - bottom, right - left, bottom - top);
            Gl.BindTextureUnit(LCD_UNIT, layer.Touch ? _bottom : _selectedTop);
            Gl.ProgramUniform1i(_program, ROTATED, !layer.Touch && _selectedTop != _top ? TRANSPOSE : UPRIGHT);
            Gl.ProgramUniform1f(_program, SOURCE_X, layer.Source.X);
            Gl.ProgramUniform1f(_program, SOURCE_Y, layer.Source.Y);
            Gl.ProgramUniform1f(_program, SOURCE_WIDTH, layer.Source.W);
            Gl.ProgramUniform1f(_program, SOURCE_HEIGHT, layer.Source.H);
            Gl.ProgramUniform1i(_program, STYLE, (int)layer.Style);
            Gl.ProgramUniform1f(_program, WIDTH, r.W);
            Gl.ProgramUniform1f(_program, HEIGHT, r.H);
            Gl.DrawArraysInstanced(Gl.TRIANGLES, FIRST_VERTEX, TRIANGLE_VERTICES, INSTANCE_COUNT);
        }
    }

    private const int FIRST_LAYER = 0, TOP_WIDTH = 400, BOTTOM_WIDTH = 320, LCD_HEIGHT = 240;
    private const int BYTES_PER_PIXEL = 4, SNAPSHOT_LIFETIME = 12;
    private const int PRIMARY = 0, ALTERNATE = 1, BASE_LEVEL = 0, MIP_LEVELS = 1;
    private const int TEXTURE_COUNT = 1, LAYER_COUNT = 1, ORIGIN = 0;
    private const int COLOR_TARGET = 0, ENABLED = 1, COMPONENTS = 4, BLACK = 0;
    private const int LCD_UNIT = 0, DEFAULT_SAMPLER = 0;
    private const int SOURCE_X = 0, SOURCE_Y = 1, SOURCE_WIDTH = 2, SOURCE_HEIGHT = 3;
    private const int STYLE = 4, WIDTH = 5, HEIGHT = 6, ROTATED = 7, TRANSPOSE = 1, UPRIGHT = 0;
    private const int FIRST_VERTEX = 0, TRIANGLE_VERTICES = 3, INSTANCE_COUNT = 1;
    private const int POINTER_MASK = 65535, POINTER_SHIFT = 16, POINTER_RADIUS = 14, POINTER_DIAMETER = 28;
    private const int FBO_COUNT = 1, DEFAULT_FBO = 0;

    private static uint _top, _bottom, _program, _capture, _captureFbo;
    private static readonly (uint Texture, long Frame)[] HIGH = new (uint, long)[2];
    private static uint _selectedTop;
    internal static volatile int Pointer;

    private static uint _Texture(int width, int height)
    {
        uint tex;
        Gl.CreateTextures(Gl.TEXTURE_2D, TEXTURE_COUNT, &tex);
        Gl.TextureStorage2D(tex, MIP_LEVELS, Gl.RGBA8, width, height);
        Gl.TextureParameteri(tex, Gl.TEXTURE_MIN_FILTER, (int)Gl.LINEAR);
        Gl.TextureParameteri(tex, Gl.TEXTURE_MAG_FILTER, (int)Gl.LINEAR);
        Gl.TextureParameteri(tex, Gl.TEXTURE_WRAP_S, (int)Gl.CLAMP_TO_EDGE);
        Gl.TextureParameteri(tex, Gl.TEXTURE_WRAP_T, (int)Gl.CLAMP_TO_EDGE);
        return tex;
    }

    internal static void Init()
    {
        _top = _Texture(TOP_WIDTH, LCD_HEIGHT);
        _bottom = _Texture(BOTTOM_WIDTH, LCD_HEIGHT);
        var vs = Gl.Compile(Gl.VERTEX_SHADER, LcdShaders.VERTEX, out var a);
        var fs = Gl.Compile(Gl.FRAGMENT_SHADER, LcdShaders.FRAGMENT, out var b);
        if (vs == 0 || fs == 0) throw new InvalidOperationException(a + b);

        _program = Gl.Link(vs, fs, out var log);
        if (_program == 0) throw new InvalidOperationException(log);

        if (!Gpu.Vulkan.Requested) return;

        Gpu.Vulkan.Lcd(_program);
    }

    internal static void Snapshot(uint source, int start, uint destination, int scale)
    {
        ref var slot = ref HIGH[destination == Runtime.VRAM_BASE ? PRIMARY : ALTERNATE];
        if (slot.Texture == 0) slot.Texture = _Texture(LCD_HEIGHT * scale, TOP_WIDTH * scale);
        Gl.CopyImageSubData(source, Gl.TEXTURE_2D, BASE_LEVEL, ORIGIN, start, ORIGIN, slot.Texture,
            Gl.TEXTURE_2D, BASE_LEVEL, ORIGIN, ORIGIN, ORIGIN, LCD_HEIGHT * scale, TOP_WIDTH * scale, LAYER_COUNT);
        slot.Frame = Gpu.Pica.Frame;
    }

    internal static void Upload(uint[] top, uint[] bottom, uint address)
    {
        var slot = HIGH[address == Runtime.VRAM_BASE ? PRIMARY : ALTERNATE];
        _selectedTop = ScreenComposition.Widen && !ScreenComposition.Expand && Gpu.Pica.Frame - slot.Frame < SNAPSHOT_LIFETIME
            && slot.Texture != 0 ? slot.Texture : _top;
        if (_selectedTop == _top)
            fixed (uint* p = top) Gl.TextureSubImage2D(_top, BASE_LEVEL, ORIGIN, ORIGIN, TOP_WIDTH, LCD_HEIGHT, Gl.BGRA, Gl.UNSIGNED_BYTE, p);
        fixed (uint* p = bottom) Gl.TextureSubImage2D(_bottom, BASE_LEVEL, ORIGIN, ORIGIN, BOTTOM_WIDTH, LCD_HEIGHT, Gl.BGRA, Gl.UNSIGNED_BYTE, p);
    }

    internal static void Draw(int width, int height, ScreenComposition.Layer[] layers, uint target = 0)
    {
        var (x, y, s) = ScreenComposition.Fit(width, height, layers);
        Gl.BindFramebuffer(Gl.DRAW_FRAMEBUFFER, target);
        Gl.Disable(Gl.SCISSOR_TEST);
        Gl.Disable(Gl.DEPTH_TEST);
        Gl.Disable(Gl.STENCIL_TEST);
        Gl.Disable(Gl.CULL_FACE);
        Gl.Disablei(Gl.BLEND, COLOR_TARGET);
        Gl.ColorMaski(COLOR_TARGET, ENABLED, ENABLED, ENABLED, ENABLED);
        var black = stackalloc float[COMPONENTS] { BLACK, BLACK, BLACK, ENABLED };
        Gl.ClearNamedFramebufferfv(target, Gl.COLOR, COLOR_TARGET, black);
        Gl.UseProgram(_program);
        Gl.BindSampler(LCD_UNIT, DEFAULT_SAMPLER);
        var composition = new Composition(x, y, s, height, layers);
        PixelTraversal.Apply(ref composition, FIRST_LAYER, layers.Length);

        var pointer = Pointer;
        if (pointer == 0 || !ScreenComposition.Expand || layers == ScreenComposition.LOWER) return;

        Gl.Viewport((int)(x + (Mask(pointer, POINTER_MASK) - POINTER_RADIUS) * s), height - (int)(y + (ShiftRight(pointer, POINTER_SHIFT) + POINTER_RADIUS) * s),
            (int)(POINTER_DIAMETER * s), (int)(POINTER_DIAMETER * s));
        Gl.ProgramUniform1i(_program, STYLE, (int)ScreenComposition.Style.Pointer);
        Gl.DrawArraysInstanced(Gl.TRIANGLES, FIRST_VERTEX, TRIANGLE_VERTICES, INSTANCE_COUNT);
    }

    internal static void DrawMenu(int width, int height)
    {
        var texture = MenuPanel.Texture(sampled: true);
        if (texture == 0) return;

        var (x, y, scale) = ScreenLayout.Fit(width, height);
        Gl.Viewport((int)(x + GameMenu.X * scale), (int)(y + GameMenu.Y * scale),
            (int)(GameMenu.WIDTH * scale), (int)(GameMenu.HEIGHT * scale));
        Gl.BindTextureUnit(LCD_UNIT, texture);
        Gl.ProgramUniform1i(_program, ROTATED, UPRIGHT);
        Gl.ProgramUniform1f(_program, SOURCE_X, ORIGIN);
        Gl.ProgramUniform1f(_program, SOURCE_Y, ORIGIN);
        Gl.ProgramUniform1f(_program, SOURCE_WIDTH, GameMenu.WIDTH);
        Gl.ProgramUniform1f(_program, SOURCE_HEIGHT, GameMenu.HEIGHT);
        Gl.ProgramUniform1i(_program, STYLE, (int)ScreenComposition.Style.Plain);
        Gl.DrawArraysInstanced(Gl.TRIANGLES, FIRST_VERTEX, TRIANGLE_VERTICES, INSTANCE_COUNT);
    }

    internal static void Capture(string path, ScreenComposition.Layer[] layers)
    {
        const int w = Display.WIDTH, h = Display.HEIGHT;
        if (_capture == 0)
        {
            _capture = _Texture(w, h);
            uint fbo;
            Gl.CreateFramebuffers(FBO_COUNT, &fbo);
            _captureFbo = fbo;
            Gl.NamedFramebufferTexture(fbo, Gl.COLOR_ATTACHMENT0, _capture, BASE_LEVEL);
        }

        Draw(w, h, layers, _captureFbo);
        var data = new uint[w * h];
        fixed (uint* p = data) Gl.GetTextureImage(_capture, BASE_LEVEL, Gl.BGRA, Gl.UNSIGNED_BYTE, data.Length * BYTES_PER_PIXEL, p);
        Gl.BindFramebuffer(Gl.DRAW_FRAMEBUFFER, DEFAULT_FBO);
        Display.WriteBmp(path, data, w, h, false);
        _CaptureLcd(path, layers);
    }

    static partial void _CaptureLcd(string path, ScreenComposition.Layer[] layers);
}
