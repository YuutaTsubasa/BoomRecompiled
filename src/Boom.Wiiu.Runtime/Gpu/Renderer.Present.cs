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

        var colors = new ColorSurfaces();
        colors[EMPTY] = surf;
        var key = new FramebufferKey();
        key[EMPTY] = new(surf.Tex, t.Slice);
        var fbo = _Framebuffer(key, colors, null);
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

        var key = new FramebufferKey();
        key[FramebufferKey.DEPTH] = new(surf.Tex, t.Slice);
        var fbo = _Framebuffer(key, default, surf);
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
        var filter = src.IsDepth || (src.RenderWidth == dst.RenderWidth && src.RenderHeight == dst.RenderHeight) ? Gl.NEAREST : Gl.LINEAR;
        Gl.BlitNamedFramebuffer(_readFbo, _drawFbo, EMPTY, EMPTY, src.RenderWidth, src.RenderHeight,
            EMPTY, flipY ? dst.RenderHeight : EMPTY, dst.RenderWidth, flipY ? EMPTY : dst.RenderHeight, mask, filter);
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
            d.Tex, d.Target, EMPTY, EMPTY, EMPTY, (int)(d.Target == Gl.TEXTURE_2D ? EMPTY : dstSlice), s.RenderWidth, s.RenderHeight, ENABLED);
    }

    public static void CopySurface(uint src, uint srcMip, uint srcSlice, uint dst, uint dstMip, uint dstSlice)
    {
        if (Tracing) Log.Write(string.Format(COPY_TRACE, src, srcMip, srcSlice, dst, dstMip, dstSlice));
        var sd = SurfaceDesc.Read(src);
        var dd = SurfaceDesc.Read(dst);
        if (srcMip == 0 && srcSlice == 0 && Surfaces.CopyCubeFace(sd, dd, dst, dstMip, dstSlice)) return;

        var isDepth = HasAny(sd.Use, WORD_BYTES);
        var s = Surfaces.TextureOrTarget(src, sd, srcMip, isDepth);
        var d = Surfaces.Target(new TargetDesc(dd, dstMip, dstSlice, HasAny(dd.Use, WORD_BYTES), dst), copy: true);
        if (s is null || d is null) return;

        if (s.IsDepth != d.IsDepth) { _Warn(DEPTH_COPY_ERROR); return; }

        var sameFormat = _Compatible(s, d);
        if (sameFormat && s.RenderWidth == d.RenderWidth && s.RenderHeight == d.RenderHeight)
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
        Surfaces.Alias(addr, Math.Max(ENABLED, ShiftRight(dd.Width, (int)mip)), Math.Max(ENABLED, ShiftRight(dd.Height, (int)mip)), src);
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
            var scale = RenderQuality.CURRENT.Television;
            if (src.Address != _tvAddress) _cleanFrame = null;
            _tvAddress = src.Address;
            _tv ??= Surfaces.Standalone(Display.WIDTH * scale, Display.HEIGHT * scale, Gl.RGBA8);
            _Blit(src, t.Slice, _tv, EMPTY);
        }

        const uint gamePad = 4;
        if (!HasAny(target, gamePad)) return;

        _drc ??= Surfaces.Standalone(DRC_WIDTH, DRC_HEIGHT, Gl.RGBA8);
        _Blit(src, t.Slice, _drc, EMPTY);
    }

    private static (float X, float Y, float Scale, bool Fill) _FitTv(int ww, int wh, SDL_Rect tv, ref SDL_Rect pad)
    {
        var (x, y, scale) = ScreenLayout.Fit(ww, wh);
        var wide = tv.w == Display.WIDTH && pad.w != Display.WIDTH;
        if (wide)
        {
            var view = WideView.Fit(ww, wh);
            _viewWidth = view.Width;
            if (_projected)
            {
                (x, y, scale) = (view.X, view.Y, view.Scale);
                if (pad.w > 0) pad = TvLayout.Inset(pad, view.Width);
            }
        }
        else if (tv.w > 0) _viewWidth = Display.WIDTH;
        return (x, y, scale, wide && _projected);
    }

    private static void _DrawScreens(int ww, int wh, SDL_Rect tv, SDL_Rect pad)
    {
        if (!Vulkan.Requested)
        {
            Gl.BindFramebuffer(Gl.DRAW_FRAMEBUFFER, EMPTY);
            Gl.Disable(Gl.SCISSOR_TEST);
            Gl.ColorMaski(EMPTY, ENABLED, ENABLED, ENABLED, ENABLED);
        }

        var black = stackalloc float[WORD_BYTES] { EMPTY, EMPTY, EMPTY, ENABLED };
        Gl.ClearNamedFramebufferfv(EMPTY, Gl.COLOR, EMPTY, black);
        var renderedWidth = _viewWidth;
        var (x, y, scale, wide) = _FitTv(ww, wh, tv, ref pad);
        var windowHeight = wh;
        void Blit(SDL_Rect r, int sourceW, int sourceH, bool fill = false)
        {
            var (left, right) = fill ? TvLayout.SourceRange(renderedWidth, sourceW) : (EMPTY, sourceW);
            Gl.BlitNamedFramebuffer(_readFbo, EMPTY, left, EMPTY, right, sourceH,
                (int)(x + r.x * scale), windowHeight - (int)(y + r.y * scale),
                fill ? ww : (int)(x + (r.x + r.w) * scale), fill ? EMPTY : windowHeight - (int)(y + (r.y + r.h) * scale),
                Gl.COLOR_BUFFER_BIT, Gl.LINEAR);
        }

        if (_tv is not null && tv.w > 0)
        {
            _Attach(_readFbo, _tv, EMPTY);
            Blit(tv, _tv.RenderWidth, _tv.RenderHeight, wide);
        }

        if (_drc is not null && pad.w > 0)
        {
            _Attach(_readFbo, _drc, EMPTY);
            Blit(pad, DRC_WIDTH, DRC_HEIGHT);
        }

        if (Vulkan.Requested) return;

        Gl.Enable(Gl.SCISSOR_TEST);
    }

    private static void _DrawMain(int width, int height)
    {
        var (tv, pad) = Display.Screens();
        _DrawScreens(width, height, tv, pad);
    }

    private static void _DrawPad(int width, int height) =>
        _DrawScreens(width, height, default, new SDL_Rect { w = Display.WIDTH, h = Display.HEIGHT });

    public static void Present()
    {
        var tp = System.Diagnostics.Stopwatch.GetTimestamp();
        Surfaces.Frame++;
        if (Vulkan.Requested) Vulkan.WarmNextPipeline();
        else Gl.WarmNextProgram();
        if (Vulkan.Requested && !MenuStartup.Waiting) _PresentVulkan();
        else if (!GpuThread.Headless && !MenuStartup.Waiting) _PresentGl();

        WideTv = _projected;
        _projected = false;
        _subtitles = default;
        Stats.PresentTicks += System.Diagnostics.Stopwatch.GetTimestamp() - tp;
        _CaptureDisplay();
    }

    private static void _CaptureDisplay()
    {
        Display.FrameShown(drc =>
        {
            var s = drc ? _drc : _tv;
            if (s is null) return null;

            return (_ReadPixels(s), s.RenderWidth, s.RenderHeight);
        }, _collectPhoto, _cleanFrame);
        _collectPhoto = Display.PhotoRequested;
        _cleanFrame = null;
        _worldSeen = false;
    }

    private static void _PresentGl()
    {
        int ww, wh;
        SDL_GetWindowSizeInPixels(GpuThread.Window, &ww, &wh);
        var swapped = TouchWindow.Swapped;
        if (swapped) _DrawPad(ww, wh);
        else _DrawMain(ww, wh);
        if (swapped) SDL_GL_SwapWindow(GpuThread.Window);
        else GlInterpolation.Submit(GpuThread.Window, ww, wh, Display.Source(false));
        TouchWindow.Present(GpuThread.Window, GpuThread.Context, swapped ? _DrawMain : _DrawPad,
            swapped ? Display.Source(true) : null);
    }

    private static void _PresentVulkan()
    {
        var separate = TouchWindow.Visible && Vulkan.Attached;
        var swapped = separate && TouchWindow.Swapped;
        _DrawVulkan(GpuThread.Window, swapped);
        if (!separate) return;

        Vulkan.SelectWindow(secondary: true);
        try { _DrawVulkan(TouchWindow.Window, !swapped); }
        finally { Vulkan.SelectWindow(secondary: false); }
    }

    private static void _DrawVulkan(SDL_Window* window, bool pad)
    {
        int width, height;
        if (!SDL_GetWindowSizeInPixels(window, &width, &height) || width <= 0 || height <= 0) return;

        Vulkan.Resize(width, height);
        if (pad) _DrawPad(width, height);
        else _DrawMain(width, height);
        Vulkan.Present(Display.Source(pad), game: !pad);
    }
}
