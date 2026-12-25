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
    public static void ClearColor(uint cb, float r, float g, float b, float a)
    {
        if (Tracing) Log.Write(string.Format(CLEAR_TRACE, M.R32(cb + IMAGE_OFFSET), r, g, b, a));
        var t = new TargetDesc(SurfaceDesc.Read(cb), M.R32(cb + VIEW_START), M.R32(cb + VIEW_COUNT), false, cb);
        var surf = Surfaces.Target(t);
        if (surf is null) return;

        var fbo = _Framebuffer([surf, null, null, null, null, null, null, null], [t.Slice, EMPTY, EMPTY, EMPTY, EMPTY, EMPTY, EMPTY, EMPTY], null, EMPTY);
        Gl.Disable(Gl.SCISSOR_TEST);
        Gl.ColorMaski(EMPTY, ENABLED, ENABLED, ENABLED, ENABLED);
        var c = stackalloc float[WORD_BYTES] { r, g, b, a };
        if (surf.Fmt.Integer) { var ci = stackalloc int[WORD_BYTES] { (int)r, (int)g, (int)b, (int)a }; Gl.ClearNamedFramebufferiv(fbo, Gl.COLOR, EMPTY, ci); }
        else Gl.ClearNamedFramebufferfv(fbo, Gl.COLOR, EMPTY, c);
        Gl.Enable(Gl.SCISSOR_TEST);
    }

    public static void ClearDepthStencil(uint db, float depth, uint stencil, uint mode)
    {
        var t = new TargetDesc(SurfaceDesc.Read(db), M.R32(db + VIEW_START), M.R32(db + VIEW_COUNT), true, db);
        var surf = Surfaces.Target(t);
        if (surf is null) return;

        var fbo = _Framebuffer(new GlSurface?[COLOR_SLOTS], new uint[COLOR_SLOTS], surf, t.Slice);
        Gl.Disable(Gl.SCISSOR_TEST);
        Gl.DepthMask(ENABLED);
        Gl.StencilMaskSeparate(Gl.FRONT_AND_BACK, STENCIL_MASK);
        var hasStencil = surf.Fmt.Format == Gl.DEPTH_STENCIL;
        if (Mask(mode, CHANNEL_MASK) == CHANNEL_MASK && hasStencil) Gl.ClearNamedFramebufferfi(fbo, Gl.DEPTH_STENCIL, EMPTY, depth, (int)stencil);
        else
        {
            if (HasAny(mode, ENABLED)) Gl.ClearNamedFramebufferfv(fbo, Gl.DEPTH, EMPTY, &depth);
            if (HasAny(mode, HALF_BYTES) && hasStencil) { var st = (int)stencil; Gl.ClearNamedFramebufferiv(fbo, Gl.STENCIL, EMPTY, &st); }
        }

        Gl.Enable(Gl.SCISSOR_TEST);
    }

    private static void _Blit(GlSurface src, uint srcSlice, GlSurface dst, uint dstSlice, bool flipY = false)
    {
        _Attach(_readFbo, src, srcSlice);
        _Attach(_drawFbo, dst, dstSlice);
        Gl.Disable(Gl.SCISSOR_TEST);
        Gl.ColorMaski(EMPTY, ENABLED, ENABLED, ENABLED, ENABLED);
        var mask = src.IsDepth ? Gl.DEPTH_BUFFER_BIT : Gl.COLOR_BUFFER_BIT;
        var filter = src.IsDepth || (src.Width == dst.Width && src.Height == dst.Height) ? Gl.NEAREST : Gl.LINEAR;
        Gl.BlitNamedFramebuffer(_readFbo, _drawFbo, EMPTY, EMPTY, (int)src.Width, (int)src.Height,
            EMPTY, flipY ? (int)dst.Height : EMPTY, (int)dst.Width, flipY ? EMPTY : (int)dst.Height, mask, filter);
        Gl.Enable(Gl.SCISSOR_TEST);
    }

    private static void _Attach(uint fbo, GlSurface s, uint slice)
    {
        var att = s.IsDepth
            ? (s.Fmt.Format == Gl.DEPTH_STENCIL
                ? Gl.DEPTH_STENCIL_ATTACHMENT
                : Gl.DEPTH_ATTACHMENT)
            : Gl.COLOR_ATTACHMENT0;

        Gl.NamedFramebufferTexture(fbo, Gl.COLOR_ATTACHMENT0, EMPTY, EMPTY);
        Gl.NamedFramebufferTexture(fbo, Gl.DEPTH_STENCIL_ATTACHMENT, EMPTY, EMPTY);
        if (s.Target == Gl.TEXTURE_2D) Gl.NamedFramebufferTexture(fbo, att, s.Tex, EMPTY);
        else Gl.NamedFramebufferTextureLayer(fbo, att, s.Tex, EMPTY, (int)slice);
        if (s.IsDepth) return;

        var buffer = Gl.COLOR_ATTACHMENT0;
        Gl.NamedFramebufferDrawBuffers(fbo, ENABLED, &buffer);
    }

    private static bool _Compatible(GlSurface source, GlSurface dest) =>
    source.Fmt.Internal == dest.Fmt.Internal ||
    (source.Fmt.Compressed && dest.Fmt.Compressed && source.Fmt.Bits == dest.Fmt.Bits);

    private static void _CopyImage(GlSurface s, GlSurface d, uint srcSlice, uint dstSlice)
    {
        if (Tracing) { Log.Write(string.Format(SOURCE_TRACE, s.Address, s.Format, s.Width, s.Height, d.Address, d.Format, d.Width, d.Height)); DumpSurface(s, COPY_SOURCE); }

        Gl.CopyImageSubData(s.Tex, s.Target, EMPTY, EMPTY, EMPTY, (int)(s.Target == Gl.TEXTURE_2D ? EMPTY : srcSlice),
            d.Tex, d.Target, EMPTY, EMPTY, EMPTY, (int)(d.Target == Gl.TEXTURE_2D ? EMPTY : dstSlice), (int)s.Width, (int)s.Height, ENABLED);
    }

    public static void CopySurface(uint src, uint srcMip, uint srcSlice, uint dst, uint dstMip, uint dstSlice)
    {
        if (Tracing) Log.Write(string.Format(COPY_TRACE, src, srcMip, srcSlice, dst, dstMip, dstSlice));
        var sd = SurfaceDesc.Read(src);
        var dd = SurfaceDesc.Read(dst);
        var isDepth = HasAny(sd.Use, WORD_BYTES);
        var s = Surfaces.TextureOrTarget(src, sd, srcMip, isDepth);
        var d = Surfaces.Target(new TargetDesc(dd, dstMip, dstSlice, HasAny(dd.Use, WORD_BYTES), dst));
        if (s is null || d is null) return;

        if (s.IsDepth != d.IsDepth) { _Warn(DEPTH_COPY_ERROR); return; }

        var sameFormat = _Compatible(s, d);
        if (sameFormat && s.Width == d.Width && s.Height == d.Height)
        {
            _CopyImage(s, d, srcSlice, dstSlice);
        }
        else
        {
            if (s.Fmt.Compressed || d.Fmt.Compressed) { _Warn(string.Format(COMPRESSED_COPY_ERROR, s.Width, s.Height, d.Width, d.Height)); return; }

            _Blit(s, srcSlice, d, dstSlice);
        }

        if (dstMip != 0) return;

        Surfaces.WriteBack(d, dd, dstSlice);
    }

    public static void ConvertDepth(uint db, uint dst, uint mip, uint slice)
    {
        var t = new TargetDesc(SurfaceDesc.Read(db), M.R32(db + VIEW_START), M.R32(db + VIEW_COUNT), true, db);
        var src = Surfaces.Target(t);
        if (src is null) return;

        var dd = SurfaceDesc.Read(dst);
        var addr = mip == 0 ? dd.Image : dd.MipPtr + dd.MipOffset(dst, (int)mip);
        Surfaces.Alias(addr, Math.Max(ENABLED, ShiftRight(dd.Width, (int)mip)), Math.Max(ENABLED, ShiftRight(dd.Height, (int)mip)), dd.Format, src);
    }

    public static void CopyToScanBuffer(uint cb, uint target)
    {
        if (Tracing) Log.Write(string.Format(SCAN_TRACE, cb, target));
        var t = new TargetDesc(SurfaceDesc.Read(cb), M.R32(cb + VIEW_START), M.R32(cb + VIEW_COUNT), false, cb);
        var src = Surfaces.Target(t);
        if (src is null) return;

        if (Tracing) { Log.Write(string.Format(SCAN_BUFFER_TRACE, src.Address, src.Width, src.Height, src.Format)); DumpSurface(src, string.Format(SCAN_NAME, target)); }

        if (HasAny(target, ENABLED))
        {
            _tv ??= Surfaces.Standalone(Display.WIDTH, Display.HEIGHT, Gl.RGBA8);
            _Blit(src, t.Slice, _tv, EMPTY);
        }

        const uint gamePad = 4;
        if (!HasAny(target, gamePad)) return;

        _drc ??= Surfaces.Standalone(DRC_WIDTH, DRC_HEIGHT, Gl.RGBA8);
        _Blit(src, t.Slice, _drc, EMPTY);
    }

    private static void _DrawScreens(int ww, int wh, SDL_Rect tv, SDL_Rect pad)
    {
        Gl.BindFramebuffer(Gl.DRAW_FRAMEBUFFER, EMPTY);
        Gl.Disable(Gl.SCISSOR_TEST);
        Gl.ColorMaski(EMPTY, ENABLED, ENABLED, ENABLED, ENABLED);
        var black = stackalloc float[WORD_BYTES] { EMPTY, EMPTY, EMPTY, ENABLED };
        Gl.ClearNamedFramebufferfv(EMPTY, Gl.COLOR, EMPTY, black);
        var (x, y, scale) = ScreenLayout.Fit(ww, wh);
        var windowHeight = wh;
        void Blit(SDL_Rect r, int sourceW, int sourceH)
        {
            Gl.BlitNamedFramebuffer(_readFbo, EMPTY, EMPTY, EMPTY, sourceW, sourceH,
                (int)(x + r.x * scale), windowHeight - (int)(y + r.y * scale),
                (int)(x + (r.x + r.w) * scale), windowHeight - (int)(y + (r.y + r.h) * scale),
                Gl.COLOR_BUFFER_BIT, Gl.LINEAR);
        }

        if (_tv is not null && tv.w > 0)
        {
            _Attach(_readFbo, _tv, EMPTY);
            Blit(tv, Display.WIDTH, Display.HEIGHT);
        }

        if (_drc is not null && pad.w > 0)
        {
            _Attach(_readFbo, _drc, EMPTY);
            Blit(pad, DRC_WIDTH, DRC_HEIGHT);
        }

        var (menu, target, width, height) = MenuPanel.Artwork(tv);
        if (menu != 0)
        {
            Gl.NamedFramebufferTexture(_readFbo, Gl.COLOR_ATTACHMENT0, menu, EMPTY);
            Blit(target, width, height);
        }

        Gl.Enable(Gl.SCISSOR_TEST);
    }

    private static void _DrawMain(int width, int height)
    {
        var (tv, pad) = Display.Screens();
        _DrawScreens(width, height, tv, pad);
    }

    private static void _DrawPad(int width, int height) =>
        _DrawScreens(width, height, default, new SDL_Rect { w = Display.WIDTH, h = Display.HEIGHT });

    internal static void ReadSettingsBackground(uint[] pixels)
    {
        if (_tv == null) return;

        fixed (uint* p = pixels)
            Gl.GetTextureImage(_tv.Tex, EMPTY, Gl.BGRA, Gl.UNSIGNED_BYTE, pixels.Length * WORD_BYTES, p);
    }

    internal static void Redraw()
    {
        if (MenuStartup.Waiting) return;

        if (Vulkan.Requested) { _PresentVulkan(); return; }

        if (GpuThread.Headless) return;

        int ww, wh;
        SDL_GetWindowSizeInPixels(GpuThread.Window, &ww, &wh);
        var swapped = TouchWindow.Swapped;
        var (tv, pad) = Display.Screens();
        if (swapped) _DrawScreens(ww, wh, default, new SDL_Rect { w = Display.WIDTH, h = Display.HEIGHT });
        else _DrawScreens(ww, wh, tv, pad);
        SDL_GL_SwapWindow(GpuThread.Window);
        TouchWindow.Present(GpuThread.Window, GpuThread.Context, swapped ? _DrawMain : _DrawPad);
    }

    public static void Present()
    {
        var tp = System.Diagnostics.Stopwatch.GetTimestamp();
        Surfaces.Frame++;
        NativePause.Observe(_tv?.Tex ?? EMPTY);
        Redraw();
        Stats.PresentTicks += System.Diagnostics.Stopwatch.GetTimestamp() - tp;
        Display.FrameShown(drc =>
        {
            var s = drc ? _drc : _tv;
            if (s is null) return null;

            var px = new uint[s.Width * s.Height];
            fixed (uint* p = px) Gl.GetTextureImage(s.Tex, EMPTY, Gl.BGRA, Gl.UNSIGNED_BYTE, px.Length * WORD_BYTES, p);
            return (px, (int)s.Width, (int)s.Height);
        });
    }

    private static void _PresentVulkan()
    {
        int ww, wh;
        SDL_GetWindowSizeInPixels(GpuThread.Window, &ww, &wh);
        if (ww <= 0 || wh <= 0) return;

        Vulkan.Resize(ww, wh);
        var black = stackalloc float[WORD_BYTES] { EMPTY, EMPTY, EMPTY, ENABLED };
        Gl.ClearNamedFramebufferfv(EMPTY, Gl.COLOR, EMPTY, black);
        var (x, y, scale) = ScreenLayout.Fit(ww, wh);
        var height = wh;
        var (tv, pad) = Display.Screens();
        BlitSurface(_tv, tv);
        BlitSurface(_drc, pad);
        var (menu, target, sourceW, sourceH) = MenuPanel.Artwork(tv);
        if (menu != 0)
        {
            Gl.NamedFramebufferTexture(_readFbo, Gl.COLOR_ATTACHMENT0, menu, EMPTY);
            Blit(sourceW, sourceH, target);
        }

        Vulkan.Present();

        void BlitSurface(GlSurface? source, SDL_Rect rect)
        {
            if (source is null || rect.w <= 0 || rect.h <= 0) return;

            _Attach(_readFbo, source, EMPTY);
            Blit((int)source.Width, (int)source.Height, rect);
        }

        void Blit(int width, int rows, SDL_Rect rect)
        {
            Gl.BlitNamedFramebuffer(_readFbo, EMPTY, EMPTY, EMPTY, width, rows,
                (int)(x + rect.x * scale), height - (int)(y + rect.y * scale),
                (int)(x + (rect.x + rect.w) * scale), height - (int)(y + (rect.y + rect.h) * scale),
                Gl.COLOR_BUFFER_BIT, Gl.LINEAR);
        }
    }
}
