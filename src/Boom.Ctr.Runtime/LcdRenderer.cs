using static BitHelper;
using Boom.Wiiu.Gpu;

namespace Boom.Ctr;

internal static unsafe class LcdRenderer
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
    private const string VERTEX = """
        #version 450
        out vec2 uv;
        void main(){
            vec2 p=vec2((gl_VertexID<<1)&2,gl_VertexID&2);
            gl_Position=vec4(p*2.-1.,0.,1.);
            uv=vec2(p.x,1.-p.y);
        }
        """;
    private const string FRAGMENT = """
        #version 450
        layout(binding=0) uniform sampler2D lcd;
        layout(location=0) uniform float sx;
        layout(location=1) uniform float sy;
        layout(location=2) uniform float sw;
        layout(location=3) uniform float sh;
        layout(location=4) uniform int style;
        layout(location=5) uniform float width;
        layout(location=6) uniform float height;
        layout(location=7) uniform int rotated;
        in vec2 uv;
        out vec4 color;
        void main(){
            vec2 size=vec2(width,height);
            vec2 span=vec2(sw,sh);
            vec2 tc=(vec2(sx,sy)+clamp(uv*span,vec2(.5),span-.5))/textureSize(lcd,0);
            if(rotated==1) tc=1.-uv.yx;
            vec3 rgb=texture(lcd,tc).rgb;
            if(style==1){
                vec3 blur=vec3(0);
                for(int y=-2;y<=2;y++)
                for(int x=-2;x<=2;x++) blur+=texture(lcd,tc+vec2(x,y)*.023).rgb;
                rgb=mix(vec3(.025,.068,.135),blur/25.,.23)*(1.-.86*dot(uv-.5,uv-.5));
            }else if(style==2 || style==3 || style==6){
                float radius=style==3 ? min(width,height)*.50 :
                    style==6 ? min(23.,height*.25) : min(16.,height*.15);
                vec2 d=abs((uv-.5)*size)-size*.5+radius;
                float edge=length(max(d,0.))+min(max(d.x,d.y),0.)-radius;
                if(edge>0.) discard;
                if(style!=6 && edge> -2.) rgb=mix(rgb,vec3(.32,.78,.98),.82);
            }else if(style==4){
                vec2 px=1./textureSize(lcd,0);
                if(max(max(rgb.r,rgb.g),rgb.b)<.1){
                    float border=0.;
                    for(int y=-1;y<=1;y++)
                    for(int x=-1;x<=1;x++) border=max(border,texture(lcd,tc+px*vec2(x,y)).g);
                    if(border<.1) discard;
                }
            }
            if(style==5){
                float d=length(uv-.5);
                if(d>.5 || (d>.1 && d<.29)) discard;
                rgb=d>.43 || (d>.1 && d<.35) ? vec3(.04,.10,.18) : vec3(1.,.93,.45);
            }
            color=vec4(rgb,1.);
        }
        """;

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
        var vs = Gl.Compile(Gl.VERTEX_SHADER, VERTEX, out var a);
        var fs = Gl.Compile(Gl.FRAGMENT_SHADER, FRAGMENT, out var b);
        if (vs == 0 || fs == 0) throw new InvalidOperationException(a + b);

        _program = Gl.Link(vs, fs, out var log);
        if (_program == 0) throw new InvalidOperationException(log);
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
        var (x, y, s) = ScreenLayout.Fit(width, height);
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
        if (pointer == 0 || !ScreenComposition.Expand) return;

        Gl.Viewport((int)(x + (Mask(pointer, POINTER_MASK) - POINTER_RADIUS) * s), height - (int)(y + (ShiftRight(pointer, POINTER_SHIFT) + POINTER_RADIUS) * s),
            (int)(POINTER_DIAMETER * s), (int)(POINTER_DIAMETER * s));
        Gl.ProgramUniform1i(_program, STYLE, (int)ScreenComposition.Style.Pointer);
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
    }
}
