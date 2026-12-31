using System.Buffers.Binary;
using static BitHelper;
using Boom.Wiiu.Gpu;

namespace Boom.Ctr.Gpu;

internal static unsafe partial class Surfaces
{
    private readonly struct UploadDepth(Surface s, uint va, uint[] px) : IPixelVisitor
    {
        public void Visit(int index)
        {
            int x = index % s.Width, y = index / s.Width;
            var a = va + PicaTexture.TiledOffset(x, y, s.Width, s.Bpp);
            uint d = s.Format switch { 0 => ShiftRight(M.R16(a) * EXPAND_16, STENCIL_BITS), DEPTH_24 => Combine(M.R16(a), ShiftLeft(M.R8(a + UPPER_BYTE), HALF_BITS)), _ => Mask(M.R32(a), DEPTH_MASK) };
            uint st = s.Format == Target.DEPTH_STENCIL ? M.R8(a + STENCIL_OFFSET) : CLEAR_STENCIL;
            if (s.Format == 0) d = (uint)(M.R16(a) / MAX_DEPTH_16 * DEPTH_MASK);
            px[(s.Height - 1 - y) * s.Width + x] = Combine(ShiftLeft(d, STENCIL_BITS), st);
        }
    }

    private readonly struct UploadColor(Surface s, uint va, byte[] rgba, uint f) : IPixelVisitor
    {
        public void Visit(int index)
        {
            int x = index % s.Width, y = index / s.Width;
            var c = PicaTexture.ReadPixel(f, va + PicaTexture.TiledOffset(x, y, s.Width, s.Bpp));
            var o = ((s.Height - 1 - y) * s.Width + x) * RGBA_BYTES;
            rgba[o] = c.R; rgba[o + 1] = c.G; rgba[o + BLUE] = c.B; rgba[o + ALPHA] = c.A;
        }
    }

    private readonly struct DownloadDepth(Surface s, uint va, uint[] px) : IPixelVisitor
    {
        public void Visit(int index)
        {
            int x = index % s.Width, y = index / s.Width;
            var v = px[(s.Height - 1 - y) * s.Width + x];
            var a = va + PicaTexture.TiledOffset(x, y, s.Width, s.Bpp);
            var d = ShiftRight(v, STENCIL_BITS);
            switch (s.Format)
            {
                case DEPTH_16: M.W16(a, (ushort)ShiftRight(d, BYTE_BITS)); break;
                case DEPTH_24: M.W16(a, (ushort)d); M.W8(a + UPPER_BYTE, (byte)ShiftRight(d, HALF_BITS)); break;
                default: M.W32(a, Combine(d, ShiftLeft(Mask(v, BYTE_MASK), STENCIL_SHIFT))); break;
            }
        }
    }

    private readonly struct DownloadColor(Surface s, uint va, byte[] rgba, uint f) : IPixelVisitor
    {
        public void Visit(int index)
        {
            int x = index % s.Width, y = index / s.Width;
            var o = ((s.Height - 1 - y) * s.Width + x) * RGBA_BYTES;
            var address = va + PicaTexture.TiledOffset(x, y, s.Width, s.Bpp);
            if (f == RGBA_FORMAT && !M.CHECKED && BitConverter.IsLittleEndian)
            {
                M.W32(address, BinaryPrimitives.ReadUInt32BigEndian(rgba.AsSpan(o)));
                return;
            }

            PicaTexture.WritePixel(f, address, rgba[o], rgba[o + 1], rgba[o + BLUE], rgba[o + ALPHA]);
        }
    }

    private readonly ref struct ScreenRows(Span<byte> target, int stride) : IPixelVisitor
    {
        private readonly Span<byte> _target = target;
        public void Visit(int y) => SCREEN.AsSpan((LAST_COLUMN - y) * stride, stride).CopyTo(_target[(y * stride)..]);
    }

    private readonly struct Overlap(uint pa, uint size, bool flush) : IPixelVisitor
    {
        public void Visit(int index)
        {
            var s = ALL[index];
            if (!_Overlaps(s, pa, size)) return;

            if (flush) _Flush(s);
            else { s.CpuDirty = true; s.GpuDirty = false; }
        }
    }

    private struct Lookup(Target target) : IPixelVisitor
    {
        public Surface? Match;

        public void Visit(int index)
        {
            var s = ALL[index];
            if (Match != null || !target.Matches(s)) return;

            Match = s;
        }
    }

    private const int RGBA_FORMAT = 0, MAX_CACHED_BYTES = 1024 * 1024 * RGBA_BYTES;
    [ThreadStatic] private static byte[]? _readback;

    private const uint EXPAND_16 = 0x101u;
    private const int STENCIL_OFFSET = 3;
    private const uint CLEAR_STENCIL = 0u;
    private const double MAX_DEPTH_16 = 65535.0;
    private const int DEPTH_MASK = 0xFFFFFF, STENCIL_BITS = 8, DEPTH_16 = 0, BYTE_BITS = 8, UPPER_BYTE = 2;
    private const int HALF_BITS = 16, BYTE_MASK = 0xFF, STENCIL_SHIFT = 24, BLUE = 2, ALPHA = 3;
    private const int LAST_COLUMN = 399, DEPTH_24 = 2, RGB_FORMAT = 1, RGB_BYTES = 3, SHORT_BYTES = 2;
    private const int LEVELS = 1, NO_TEXTURE = 0, GL_COUNT = 1, ORIGIN = 0, DEPTH_BYTES = 4, RGBA_BYTES = 4;
    private const int NATIVE_SCALE = 1, LCD_HEIGHT = 240, LCD_WIDTH = 400, BASE_LEVEL = 0, FIRST = 0;

    private static readonly List<Surface> ALL = new();
    private static readonly Dictionary<(uint, uint), uint> FBOS = new();
    private static readonly TargetPair COLOR_PAIR = new(_Release), DEPTH_PAIR = new(_Release);
    public static Surface? Current, CurrentDepth;

    public static Surface Get(uint pa, int w, int h, uint format, bool depth, int scale)
    {
        var requested = new Target(pa, w, h, format, depth, scale);
        var lookup = new Lookup(requested);
        PixelTraversal.Apply(ref lookup, FIRST, ALL.Count);
        if (lookup.Match is { } current)
        {
            _Sync(current);
            return current;
        }

        Surface? restored = null;
        Array.ForEach(ALL.ToArray(), s =>
        {
            if (!_Overlaps(s, pa, (uint)(w * h * RGBA_BYTES))) return;

            _Flush(s);
            ALL.Remove(s);
            var pair = s.Depth ? DEPTH_PAIR : COLOR_PAIR;
            var retired = pair.Retire(s, requested);
            restored ??= retired;
        });

        if (restored != null)
        {
            var va = Pica.ToVirtual(pa);
            var region = M.Region(va);
            if ((ulong)va + restored.Size <= (ulong)region.Start + region.Size)
            {
                ALL.Add(restored);
                _Sync(restored);
                return restored;
            }

            _Release(restored);
        }

        var n = new Surface
        {
            Address = pa, Width = w, Height = h, Format = format, Depth = depth, Scale = scale,
            Bpp = depth ? format switch { 0 => SHORT_BYTES, DEPTH_24 => RGB_BYTES, _ => RGBA_BYTES } : format switch { 0 => RGBA_BYTES, RGB_FORMAT => RGB_BYTES, _ => SHORT_BYTES },
        };
        uint tex;
        Gl.CreateTextures(Gl.TEXTURE_2D, GL_COUNT, &tex);
        uint storage = depth ? Gl.DEPTH24_STENCIL8 : Gl.RGBA8;
        Gl.TextureStorage2D(tex, LEVELS, storage, w * scale, h * scale);
        n.Native = n.Tex = tex;
        if (scale != NATIVE_SCALE)
        {
            uint native;
            Gl.CreateTextures(Gl.TEXTURE_2D, GL_COUNT, &native);
            Gl.TextureStorage2D(native, LEVELS, storage, w, h);
            n.Native = native;
            n.NativeFbo = _TransferTarget(native, depth);
            n.LargeFbo = _TransferTarget(tex, depth);
        }

        ALL.Add(n);
        _Sync(n);
        return n;
    }

    private static uint _TransferTarget(uint texture, bool depth)
    {
        uint fbo;
        Gl.CreateFramebuffers(GL_COUNT, &fbo);
        Gl.NamedFramebufferTexture(fbo, depth ? Gl.DEPTH_STENCIL_ATTACHMENT : Gl.COLOR_ATTACHMENT0, texture, BASE_LEVEL);
        var buf = depth ? Gl.NONE : Gl.COLOR_ATTACHMENT0;
        Gl.NamedFramebufferDrawBuffers(fbo, GL_COUNT, &buf);
        return fbo;
    }

    private static void _Resolve(Surface s, bool upload)
    {
        if (s.Scale == NATIVE_SCALE) return;

        Gl.Disable(Gl.SCISSOR_TEST);
        int from = upload ? NATIVE_SCALE : s.Scale, to = upload ? s.Scale : NATIVE_SCALE;
        Gl.BlitNamedFramebuffer(upload ? s.NativeFbo : s.LargeFbo, upload ? s.LargeFbo : s.NativeFbo,
            ORIGIN, ORIGIN, s.Width * from, s.Height * from, ORIGIN, ORIGIN, s.Width * to, s.Height * to,
            s.Depth ? Combine(Gl.DEPTH_BUFFER_BIT, Gl.STENCIL_BUFFER_BIT) : Gl.COLOR_BUFFER_BIT,
            s.Depth || upload ? Gl.NEAREST : Gl.LINEAR);
    }

    public static void SnapshotLcd(uint source, uint destination)
    {
        var s = ALL.Find(s => s.Address == source && !s.Depth && !s.CpuDirty && s.Scale != NATIVE_SCALE && s.Height >= LCD_WIDTH);
        if (s == null) return;

        LcdRenderer.Snapshot(s.Tex, (s.Height - LCD_WIDTH) * s.Scale, destination, s.Scale);
    }

    private static void _Release(Surface s)
    {
        FBOS.Keys.Where(k => k.Item1 == s.Tex || k.Item2 == s.Tex).ToList().ForEach(k =>
        {
            var f = FBOS[k];
            Gl.DeleteFramebuffers(GL_COUNT, &f);
            FBOS.Remove(k);
        });

        var t = s.Tex;
        Gl.DeleteTextures(GL_COUNT, &t);
        if (s.Scale == NATIVE_SCALE) return;

        uint native = s.Native, small = s.NativeFbo, large = s.LargeFbo;
        Gl.DeleteFramebuffers(GL_COUNT, &small);
        Gl.DeleteFramebuffers(GL_COUNT, &large);
        Gl.DeleteTextures(GL_COUNT, &native);
    }

    private static bool _Overlaps(Surface s, uint pa, uint size) => pa < s.Address + s.Size && s.Address < pa + size;

    public static uint Bind(Surface? color, Surface? depth)
    {
        var key = (color?.Tex ?? NO_TEXTURE, depth?.Tex ?? NO_TEXTURE);
        if (!FBOS.TryGetValue(key, out var fbo))
        {
            Gl.CreateFramebuffers(GL_COUNT, &fbo);
            if (color is not null) Gl.NamedFramebufferTexture(fbo, Gl.COLOR_ATTACHMENT0, color.Tex, BASE_LEVEL);
            if (depth is not null) Gl.NamedFramebufferTexture(fbo, Gl.DEPTH_STENCIL_ATTACHMENT, depth.Tex, BASE_LEVEL);
            var buf = color is not null ? Gl.COLOR_ATTACHMENT0 : Gl.NONE;
            Gl.NamedFramebufferDrawBuffers(fbo, GL_COUNT, &buf);
            FBOS[key] = fbo;
        }

        Gl.BindFramebuffer(Gl.DRAW_FRAMEBUFFER, fbo);
        return fbo;
    }

    private static bool _TryClear(Surface s, uint va)
    {
        if (Gl.ClearTexImage == null || !SurfaceClear.TryGet(va, s.Width, s.Height, s.Format, s.Depth, out var value)) return false;

        var format = s.Depth ? Gl.DEPTH_STENCIL : Gl.RGBA;
        var type = s.Depth ? Gl.UNSIGNED_INT_24_8 : Gl.UNSIGNED_BYTE;
        Gl.ClearTexImage(s.Native, BASE_LEVEL, format, type, &value);
        if (s.Native != s.Tex) Gl.ClearTexImage(s.Tex, BASE_LEVEL, format, type, &value);
        return true;
    }

    private static void _Sync(Surface s)
    {
        if (!s.CpuDirty) return;

        s.CpuDirty = false;
        var va = Pica.ToVirtual(s.Address);
        if (M.Region(va).Size == 0 || _TryClear(s, va)) return;

        if (s.Depth)
        {
            var px = new uint[s.Width * s.Height];
            var upload = new UploadDepth(s, va, px);
            PixelTraversal.Apply(ref upload, FIRST, px.Length);

            fixed (uint* p = px) Gl.TextureSubImage2D(s.Native, BASE_LEVEL, ORIGIN, ORIGIN, s.Width, s.Height, Gl.DEPTH_STENCIL, Gl.UNSIGNED_INT_24_8, p);
            _Resolve(s, true);
            return;
        }

        var rgba = new byte[s.Width * s.Height * RGBA_BYTES];
        var f = PicaTexture.ColorToTransfer(s.Format);
        var color = new UploadColor(s, va, rgba, f);
        PixelTraversal.Apply(ref color, FIRST, s.Width * s.Height);

        fixed (byte* p = rgba) Gl.TextureSubImage2D(s.Native, BASE_LEVEL, ORIGIN, ORIGIN, s.Width, s.Height, Gl.RGBA, Gl.UNSIGNED_BYTE, p);
        _Resolve(s, true);
    }

    private static byte[] _ReadbackBuffer(int bytes)
    {
        if (bytes > MAX_CACHED_BYTES) return new byte[bytes];

        if (_readback == null || _readback.Length < bytes) return _readback = new byte[bytes];

        _readback.AsSpan(FIRST, bytes).Clear();
        return _readback;
    }

    private static void _Flush(Surface s)
    {
        if (!s.GpuDirty) return;

        _Resolve(s, false);
        s.GpuDirty = false;
        var va = Pica.ToVirtual(s.Address);
        if (M.Region(va).Size == 0) return;

        if (s.Depth)
        {
            var px = new uint[s.Width * s.Height];
            fixed (uint* p = px) Gl.GetTextureImage(s.Native, BASE_LEVEL, Gl.DEPTH_STENCIL, Gl.UNSIGNED_INT_24_8, px.Length * DEPTH_BYTES, p);
            var download = new DownloadDepth(s, va, px);
            PixelTraversal.Apply(ref download, FIRST, px.Length);

            return;
        }

        var bytes = s.Width * s.Height * RGBA_BYTES;
        var rgba = _ReadbackBuffer(bytes);
        fixed (byte* p = rgba) Gl.GetTextureImage(s.Native, BASE_LEVEL, Gl.RGBA, Gl.UNSIGNED_BYTE, bytes, p);
        var f = PicaTexture.ColorToTransfer(s.Format);
        var color = new DownloadColor(s, va, rgba, f);
        PixelTraversal.Apply(ref color, FIRST, s.Width * s.Height);
    }

    public static void Flush(uint pa, uint size)
    {
        var flush = new Overlap(pa, size, true);
        PixelTraversal.Apply(ref flush, FIRST, ALL.Count);
    }

    private static readonly byte[] SCREEN = new byte[240 * 400 * 3];

    public static bool CopyScreen(uint source, uint destination, int rows)
    {
        const int stride = 240 * 3;
        const uint Bgr = 0x80E0;
        var size = (uint)(stride * rows);
        var pa = Pica.ToPhysical(destination);
        var s = ALL.Find(s => s.Address == source && s.GpuDirty && !s.Depth && s.Format == 0 && s.Scale == NATIVE_SCALE &&
            s.Width == LCD_HEIGHT && s.Height == LCD_WIDTH && !_Overlaps(s, pa, size));
        if (s == null) return false;

        fixed (byte* p = SCREEN) Gl.GetTextureImage(s.Tex, BASE_LEVEL, Bgr, Gl.UNSIGNED_BYTE, SCREEN.Length, p);
        var output = M.Span(destination, (int)size);
        var transfer = new ScreenRows(output, stride);
        PixelTraversal.Apply(ref transfer, FIRST, rows);
        Invalidate(pa, size);
        return true;
    }

    public static void Invalidate(uint pa, uint size)
    {
        var invalidate = new Overlap(pa, size, false);
        PixelTraversal.Apply(ref invalidate, FIRST, ALL.Count);
    }
}
