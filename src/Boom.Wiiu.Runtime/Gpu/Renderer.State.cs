using static BitHelper;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using SDL;
using static SDL.SDL3;

namespace Boom.Wiiu.Gpu;

internal static unsafe partial class Renderer
{
    [InlineArray(COLOR_SLOTS)]
    private struct ColorSurfaces
    {
        private GlSurface? _first;
    }

    private struct ColorTargets(GpuState state, int[] outputs) : IPixelVisitor
    {
        public ColorSurfaces Colors;
        public FramebufferKey Key;
        public GlSurface? Primary;

        public void Visit(int slot)
        {
            if (Array.IndexOf(outputs, slot) < 0 || state.Color[slot] is not { } target) return;

            var color = Surfaces.Target(target);
            Colors[slot] = color;
            Key[slot] = new(color?.Tex ?? EMPTY, target.Slice);
            Primary ??= color;
        }
    }

    private readonly struct TextureBindings(uint[] textures, uint[][] samplers, (int Unit, TexKind Kind)[] used,
        int unitBase) : IPixelVisitor
    {
        public void Visit(int index)
        {
            var (unit, kind) = used[index];
            var texture = textures[unit];
            var surface = texture == 0 ? null : Surfaces.Texture(texture, out _);
            var components = surface == null ? DISABLED : M.R32(texture + COMPONENT_OFFSET);
            _BindTexture((uint)(unitBase + unit), kind, surface, components, samplers[unit]);
        }
    }

    private readonly struct BlendSlots(GpuState state) : IPixelVisitor
    {
        public void Visit(int slot) => _Blend(state, (uint)slot);
    }

    private static readonly uint[] WRAP_MODES = [Gl.REPEAT, Gl.MIRRORED_REPEAT, Gl.CLAMP_TO_EDGE, Gl.MIRROR_CLAMP_TO_EDGE, Gl.CLAMP_TO_BORDER, Gl.MIRROR_CLAMP_TO_EDGE, Gl.CLAMP_TO_BORDER, Gl.MIRROR_CLAMP_TO_EDGE];

    private static uint _Sampler(ReadOnlySpan<uint> w, bool shadow)
    {
        var key = (w[0], w[ENABLED], shadow ? Combine(w[HALF_BYTES], UNIT) : Without(w[HALF_BYTES], UNIT));
        if (SAMPLERS.TryGetValue(key, out var id)) return id;

        uint s;
        Gl.CreateSamplers(ENABLED, &s);
        Gl.SamplerParameteri(s, Gl.TEXTURE_WRAP_S, (int)WRAP_MODES[Mask(w[0], WRAP_MASK)]);
        Gl.SamplerParameteri(s, Gl.TEXTURE_WRAP_T, (int)WRAP_MODES[Extract(w[0], CHANNEL_MASK, WRAP_MASK)]);
        Gl.SamplerParameteri(s, Gl.TEXTURE_WRAP_R, (int)WRAP_MODES[Extract(w[0], WRAP_R_SHIFT, WRAP_MASK)]);
        var mag = Extract(w[0], MAG_SHIFT, WRAP_MASK);
        var min = Extract(w[0], MIP_SHIFT, WRAP_MASK);
        var mip = Extract(w[0], BORDER_SHIFT, CHANNEL_MASK);
        var linearMin = HasAny(min, ENABLED);
        Gl.SamplerParameteri(s, Gl.TEXTURE_MAG_FILTER, (int)(HasAny(mag, ENABLED) ? Gl.LINEAR : Gl.NEAREST));
        Gl.SamplerParameteri(s, Gl.TEXTURE_MIN_FILTER, (int)(mip switch
        {
            ENABLED => linearMin ? Gl.LINEAR_MIPMAP_NEAREST : Gl.NEAREST_MIPMAP_NEAREST,
            HALF_BYTES => linearMin ? Gl.LINEAR_MIPMAP_LINEAR : Gl.NEAREST_MIPMAP_LINEAR,
            _ => linearMin ? Gl.LINEAR : Gl.NEAREST,
        }));
        var aniso = Extract(w[0], COMPARE_SHIFT, WRAP_MASK);
        if (aniso > 0) Gl.SamplerParameterf(s, Gl.TEXTURE_MAX_ANISOTROPY, SignedFlag((int)aniso));
        if (shadow)
        {
            Gl.SamplerParameteri(s, Gl.TEXTURE_COMPARE_MODE, (int)Gl.COMPARE_REF_TO_TEXTURE);
            Gl.SamplerParameteri(s, Gl.TEXTURE_COMPARE_FUNC, (int)(FILTER_FLAG + Extract(w[0], COMPARE_ENABLE_SHIFT, WRAP_MASK)));
        }

        SAMPLERS[key] = s;
        return s;
    }

    private static readonly int[] SWIZZLE_TABLE = [0x1903, 0x1904, 0x1905, 0x1906, 0, 1, 0, 0];

    private static void _BindTextures(uint[] texStructs, uint[][] samplers, (int Unit, TexKind Kind)[] used, int unitBase)
    {
        var bindings = new TextureBindings(texStructs, samplers, used, unitBase);
        PixelTraversal.Apply(ref bindings, EMPTY, used.Length);
    }

    private static void _BindTexture(uint glUnit, TexKind kind, GlSurface? surf, uint comp, ReadOnlySpan<uint> sampler)
    {
        const int RGBA_CHANNELS = 4;
        int* sw = stackalloc int[RGBA_CHANNELS];
        if (surf is null)
        {
            Gl.BindTextureUnit(glUnit, EMPTY);
            return;
        }

        Gl.BindTextureUnit(glUnit, surf.Tex);
        const int green = 1, blue = 2, alpha = 3, greenShift = 16, blueShift = 8;
        sw[0] = SWIZZLE_TABLE[Extract(comp, HIGH_BYTE, WRAP_MASK)];
        sw[green] = SWIZZLE_TABLE[Extract(comp, greenShift, WRAP_MASK)];
        sw[blue] = SWIZZLE_TABLE[Extract(comp, blueShift, WRAP_MASK)];
        sw[alpha] = SWIZZLE_TABLE[Mask(comp, WRAP_MASK)];
        if (!surf.IsDepth) Gl.TextureParameteriv(surf.Tex, Gl.TEXTURE_SWIZZLE_RGBA, sw);
        Gl.BindSampler(glUnit, _Sampler(sampler, kind is TexKind.Shadow2D or TexKind.Shadow2DArray));
    }

    private static uint _Framebuffer(in FramebufferKey key, in ColorSurfaces colors, GlSurface? depth) =>
        FBOS.TryGetValue(key, out var fbo) ? fbo : _CreateFramebuffer(key, colors, depth);

    private static uint _CreateFramebuffer(FramebufferKey key, ColorSurfaces colors, GlSurface? depth)
    {
        uint fbo;
        Gl.CreateFramebuffers(ENABLED, &fbo);
        var bufs = stackalloc uint[COLOR_SLOTS];
        var framebuffer = fbo;
        IndexRange.Apply(COLOR_SLOTS, i =>
        {
            var c = colors[i];
            bufs[i] = c is null ? Gl.NONE : Gl.COLOR_ATTACHMENT0 + (uint)i;
            if (c is null) return;

            if (c.Target == Gl.TEXTURE_2D) Gl.NamedFramebufferTexture(framebuffer, Gl.COLOR_ATTACHMENT0 + (uint)i, c.Tex, EMPTY);
            else Gl.NamedFramebufferTextureLayer(framebuffer, Gl.COLOR_ATTACHMENT0 + (uint)i, c.Tex, EMPTY, (int)key[i].Slice);
        });

        Gl.NamedFramebufferDrawBuffers(fbo, COLOR_SLOTS, bufs);
        if (depth is not null)
        {
            var att = depth.Fmt.Format == Gl.DEPTH_STENCIL ? Gl.DEPTH_STENCIL_ATTACHMENT : Gl.DEPTH_ATTACHMENT;
            if (depth.Target == Gl.TEXTURE_2D) Gl.NamedFramebufferTexture(fbo, att, depth.Tex, EMPTY);
            else Gl.NamedFramebufferTextureLayer(fbo, att, depth.Tex, EMPTY, (int)key[FramebufferKey.DEPTH].Slice);
        }

        var status = Gl.CheckNamedFramebufferStatus(fbo, Gl.FRAMEBUFFER);
        if (status != Gl.FRAMEBUFFER_COMPLETE) _Warn(string.Format(FRAMEBUFFER_ERROR, status, key));
        FBOS[key] = fbo;
        return fbo;
    }

    private static int _BindTargets(GpuState s, int[] outputs)
    {
        var targets = new ColorTargets(s, outputs);
        PixelTraversal.Apply(ref targets, EMPTY, COLOR_SLOTS);
        var depth = s.Depth is null ? null : Surfaces.Target(s.Depth);
        targets.Key[FramebufferKey.DEPTH] = new(depth?.Tex ?? EMPTY, s.Depth?.Slice ?? EMPTY);

        var fbo = _Framebuffer(targets.Key, targets.Colors, depth);
        Gl.BindFramebuffer(Gl.DRAW_FRAMEBUFFER, fbo);
        return (targets.Primary ?? depth)?.Scale ?? RenderQuality.NATIVE;
    }

    private static readonly uint[] BLEND_FACTORS =
    [
        0, 1, 0x300, 0x301, 0x302, 0x303, 0x304, 0x305, 0x306, 0x307, 0x308, 0, 0, 0x8001, 0x8002, 0x88F9, 0x88FA, 0x8589, 0x88FB, 0x8003, 0x8004,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
    ];
    private static readonly uint[] BLEND_OPS = [Gl.FUNC_ADD, Gl.FUNC_SUBTRACT, Gl.MIN, Gl.MAX, Gl.FUNC_REVERSE_SUBTRACT, Gl.FUNC_ADD, Gl.FUNC_ADD, Gl.FUNC_ADD];
    private static readonly uint[] STENCIL_OPS = [Gl.KEEP, Gl.BLEND_ZERO, 0x1E01, 0x1E02, 0x1E03, 0x150A, 0x8507, 0x8508];

    private static void _Blend(GpuState s, uint i)
    {
        const int separateAlphaBit = 29, alphaShift = 16;
        var on = Extract(s.BlendEnableMask, (int)i, ENABLED) != 0;
        if (!on) { Gl.Disablei(Gl.BLEND, i); }
        else
        {
            Gl.Enablei(Gl.BLEND, i);
            var b = s.Blend[i].Control;
            uint cs = Mask(b, FACTOR_MASK), cop = Extract(b, EQUATION_SHIFT, WRAP_MASK), cd = Extract(b, COLOR_SLOTS, FACTOR_MASK);
            uint @as = cs, aop = cop, ad = cd;
            if (HasAny(b, Flag(separateAlphaBit))) { @as = Extract(b, alphaShift, FACTOR_MASK); aop = Extract(b, ALPHA_OP_SHIFT, WRAP_MASK); ad = Extract(b, HIGH_BYTE, FACTOR_MASK); }

            Gl.BlendFuncSeparatei(i, BLEND_FACTORS[cs], BLEND_FACTORS[cd], BLEND_FACTORS[@as], BLEND_FACTORS[ad]);
            Gl.BlendEquationSeparatei(i, BLEND_OPS[cop], BLEND_OPS[aop]);
        }

        var m = s.ColorWriteEnable == 0 ? DISABLED : Extract(s.ChannelMasks, (int)(WORD_BYTES * i), WRITE_MASK);
        Gl.ColorMaski(i, (byte)Mask(m, ENABLED), (byte)Extract(m, ENABLED, ENABLED), (byte)Extract(m, HALF_BYTES, ENABLED), (byte)Extract(m, CHANNEL_MASK, ENABLED));
    }

    private static void _ApplyState(GpuState s, int scale)
    {
        Gl.ViewportIndexedf(EMPTY, s.VpX * scale, s.VpY * scale, s.VpW * scale, s.VpH * scale);
        Gl.DepthRange(s.VpNear, s.VpFar);
        Gl.Scissor((int)s.ScX * scale, (int)s.ScY * scale, (int)s.ScW * scale, (int)s.ScH * scale);

        var blend = new BlendSlots(s);
        PixelTraversal.Apply(ref blend, EMPTY, COLOR_SLOTS);
        Gl.BlendColor(s.BlendR, s.BlendG, s.BlendB, s.BlendA);

        if (s.DepthTest || s.DepthWrite)
        {
            Gl.Enable(Gl.DEPTH_TEST);
            Gl.DepthFunc(s.DepthTest ? FILTER_FLAG + Mask(s.DepthFunc, WRAP_MASK) : ALWAYS);
        }
        else Gl.Disable(Gl.DEPTH_TEST);
        Gl.DepthMask((byte)(s.DepthWrite ? ENABLED : EMPTY));

        _Stencil(s);
        _Rasterizer(s);
    }

    private static void _Stencil(GpuState s)
    {
        if (s.StencilTest)
        {
            Gl.Enable(Gl.STENCIL_TEST);
            Gl.StencilFuncSeparate(Gl.FRONT, FILTER_FLAG + Mask(s.FrontFunc, WRAP_MASK), (int)s.FrontRef, s.FrontPreMask);
            Gl.StencilOpSeparate(Gl.FRONT, STENCIL_OPS[Mask(s.FrontFail, WRAP_MASK)], STENCIL_OPS[Mask(s.FrontZFail, WRAP_MASK)], STENCIL_OPS[Mask(s.FrontZPass, WRAP_MASK)]);
            Gl.StencilMaskSeparate(Gl.FRONT, s.FrontWriteMask);
            if (s.BackStencil)
            {
                Gl.StencilFuncSeparate(Gl.BACK, FILTER_FLAG + Mask(s.BackFunc, WRAP_MASK), (int)s.BackRef, s.BackPreMask);
                Gl.StencilOpSeparate(Gl.BACK, STENCIL_OPS[Mask(s.BackFail, WRAP_MASK)], STENCIL_OPS[Mask(s.BackZFail, WRAP_MASK)], STENCIL_OPS[Mask(s.BackZPass, WRAP_MASK)]);
                Gl.StencilMaskSeparate(Gl.BACK, s.BackWriteMask);
            }
            else
            {
                Gl.StencilFuncSeparate(Gl.BACK, FILTER_FLAG + Mask(s.FrontFunc, WRAP_MASK), (int)s.FrontRef, s.FrontPreMask);
                Gl.StencilOpSeparate(Gl.BACK, STENCIL_OPS[Mask(s.FrontFail, WRAP_MASK)], STENCIL_OPS[Mask(s.FrontZFail, WRAP_MASK)], STENCIL_OPS[Mask(s.FrontZPass, WRAP_MASK)]);
                Gl.StencilMaskSeparate(Gl.BACK, s.FrontWriteMask);
            }
        }
        else Gl.Disable(Gl.STENCIL_TEST);
    }

    private static void _Rasterizer(GpuState s)
    {
        _Cull(s.PolygonControl);
        if (HasAny(s.PolygonControl, Flag(POLYGON_OFFSET_BIT)))
        {
            Gl.Enable(Gl.POLYGON_OFFSET_FILL);
            Gl.PolygonOffset(s.ScaleFront / SUBPIXEL_SCALE, s.OffsetFront);
        }
        else Gl.Disable(Gl.POLYGON_OFFSET_FILL);
        if (!s.RasterizerEnable) Gl.Enable(Gl.RASTERIZER_DISCARD); else Gl.Disable(Gl.RASTERIZER_DISCARD);
        if (!s.ZClip) Gl.Enable(Gl.DEPTH_CLAMP); else Gl.Disable(Gl.DEPTH_CLAMP);
        if (s.AlphaToMask) Gl.Enable(Gl.SAMPLE_ALPHA_TO_COVERAGE); else Gl.Disable(Gl.SAMPLE_ALPHA_TO_COVERAGE);
    }

    private static void _Cull(uint pc)
    {
        var cullFront = HasAny(pc, ENABLED);
        var cullBack = HasAny(pc, HALF_BYTES);
        if (cullFront || cullBack)
        {
            Gl.Enable(Gl.CULL_FACE);
            Gl.CullFace(cullFront && cullBack
                ? Gl.FRONT_AND_BACK
                : cullFront
                    ? Gl.FRONT
                    : Gl.BACK);
        }
        else Gl.Disable(Gl.CULL_FACE);
        Gl.FrontFace(HasAny(pc, WORD_BYTES) ? Gl.CW : Gl.CCW);
    }
}
