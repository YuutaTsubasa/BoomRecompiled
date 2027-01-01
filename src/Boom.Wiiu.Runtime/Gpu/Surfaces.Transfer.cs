using static BitHelper;

namespace Boom.Wiiu.Gpu;

internal static unsafe partial class Surfaces
{
    private readonly struct SurfaceLayout
    {
        public readonly uint Width, Height, Pitch, Tile, Bits, ElementBytes;
        public readonly int SliceSize;

        public SurfaceLayout(SurfaceDesc d, GlFormat format)
        {
            var block = format.Compressed ? BLOCK_EDGE : PIXEL_EDGE;
            Width = (d.Width + block - 1) / block;
            Height = (d.Height + block - 1) / block;
            Pitch = d.Pitch == 0 ? Width : d.Pitch;
            Bits = (uint)format.Bits;
            ElementBytes = Bits / BITS_PER_BYTE;
            SliceSize = (int)(Width * Height * ElementBytes);
            Tile = d.TileMode switch
            {
                0 or LINEAR_ALIGNED or LINEAR_SPECIAL => DIRECT_COPY,
                MICRO_THIN or MICRO_THICK => d.TileMode,
                _ => DEFAULT_TILE,
            };
        }
    }

    private readonly struct TiledRow(
        SurfaceLayout layout, uint swizzle, uint imageSize, byte* guest, byte* row, uint z, uint y, bool writeBack) : IPixelVisitor
    {
        public void Visit(int index)
        {
            var x = (uint)index;
            var offset = Tiling.Offset(x, y, z, layout.Bits, layout.Pitch, layout.Height, layout.Tile, swizzle, false);
            var bytes = layout.ElementBytes;
            if (offset + bytes > imageSize && imageSize != 0) return;

            _Copy(guest + offset, row + x * bytes, bytes, writeBack);
        }
    }

    private readonly struct SurfaceRows(
        SurfaceLayout layout, uint swizzle, uint imageSize, byte* guest, byte* staging, uint z, bool writeBack) : IPixelVisitor
    {
        public void Visit(int index)
        {
            var y = (uint)index;
            var stride = layout.Width * layout.ElementBytes;
            var row = staging + y * stride;
            if (layout.Tile == 0)
            {
                var offset = ((ulong)z * layout.Height + y) * layout.Pitch * layout.ElementBytes;
                _Copy(guest + offset, row, stride, writeBack);
                return;
            }

            var pixels = new TiledRow(layout, swizzle, imageSize, guest, row, z, y, writeBack);
            PixelTraversal.Apply(ref pixels, FIRST_COLUMN, (int)layout.Width);
        }
    }

    private readonly struct SurfaceUpload(SurfaceLayout layout, SurfaceDesc d, byte* staging) : IPixelVisitor
    {
        public void Visit(int index)
        {
            var target = staging + index * layout.SliceSize;
            var rows = new SurfaceRows(layout, d.Swizzle, d.ImageSize, M.Base + d.Image, target, (uint)index, false);
            PixelTraversal.Apply(ref rows, FIRST_ROW, (int)layout.Height);
        }
    }

    private const uint BLOCK_EDGE = 4u, PIXEL_EDGE = 1u;
    private const int DIRECT_COPY = 0, MICRO_THICK = 3;
    private const uint DEFAULT_TILE = 4u;
    private const int FIRST_COLUMN = 0, STAGING_SIZE_SHIFT = 20, MICRO_THIN = 2, MACRO_THIN = 4;
    private const int LINEAR_SPECIAL = 0x10, READBACK_EDGE = 256, FIRST_LAYER = 0, BYTE_ALIGNMENT = 1;
    private const int ORIGIN_X = 0, ORIGIN_Y = 0, READBACK_DEPTH = 1, FIRST_ROW = 0;

    [ThreadStatic] private static byte[]? _staging;

    private static void _Copy(byte* guest, byte* staging, uint bytes, bool writeBack)
    {
        if (writeBack) Buffer.MemoryCopy(staging, guest, bytes, bytes);
        else Buffer.MemoryCopy(guest, staging, bytes, bytes);
    }

    private static byte[] _StagingBuffer(int size)
    {
        if (_staging is null || _staging.Length < size) _staging = new byte[Math.Max(size, SignedFlag(STAGING_SIZE_SHIFT))];
        return _staging;
    }

    public static bool CopyCubeFace(SurfaceDesc source, SurfaceDesc destination, uint address, uint level, uint slice)
    {
        if (source.Dim != CUBE || source.Depth != SINGLE_LAYER || source.Mips != MIP_LEVELS || source.TileMode != LINEAR_SPECIAL ||
            !_HasCubeMips(destination, address) || level >= destination.Mips || slice >= CUBE_FACES ||
            Mask(source.Format, FORMAT_MASK) != Mask(destination.Format, FORMAT_MASK) ||
            GlFormat.From(destination.Format, false) is not { Compressed: true } format) return false;

        Span<SurfaceDesc> mips = stackalloc SurfaceDesc[(int)destination.Mips];
        var levels = _CubeLevels(destination, format, address, mips, MIP_LEVELS, BASE_MIP);
        if (levels != destination.Mips) return false;

        var target = level == BASE_MIP ? destination : mips[(int)level];
        if (source.Width != target.Width || source.Height != target.Height || source.ImageSize > int.MaxValue ||
            target.ImageSize > int.MaxValue || !M.IsMapped(source.Image, source.ImageSize) || !M.IsMapped(target.Image, target.ImageSize)) return false;

        var input = new ReadOnlySpan<byte>(M.Base + source.Image, (int)source.ImageSize);
        var output = new Span<byte>(M.Base + target.Image, (int)target.ImageSize);
        if (!CubeFace.Copy(input, source.Pitch, output, target.Pitch, target.Width, (uint)format.Bits, target.TileMode, target.Swizzle, slice)) return false;

        if (level == BASE_MIP) _Retire(GPU_WRITTEN_AT.Forget(destination.Image, destination.Width, destination.Height));

        var key = new SurfaceKey(destination.Image, destination.Width, destination.Height, CUBE_FACES, destination.Format, _GlTarget(destination.Dim), false, levels);
        if (CACHE.TryGetValue(key, out var surface)) surface.Dirty = true;
        return true;
    }

    private static bool _HasCubeMips(SurfaceDesc d, uint texture)
    {
        const int maxLevels = 14, descriptorBytes = 0x74;
        if (d.Dim != CUBE || !Gl.CubeMipmaps || texture == 0 || d.Mips is <= MIP_LEVELS or > maxLevels ||
            d.Image == 0 || d.MipPtr == 0 || d.MipSize < MIN_BYTES || d.Depth != CUBE_FACES || d.Width != d.Height ||
            d.Width > CubeFace.MAX_EDGE || !System.Numerics.BitOperations.IsPow2(d.Width) || d.TileMode is not (MICRO_THIN or MACRO_THIN) ||
            GlFormat.From(d.Format, false) is not { Compressed: true } format || !M.IsMapped(texture, descriptorBytes) ||
            !M.IsMapped(d.Image, d.ImageSize) || !M.IsMapped(d.MipPtr, d.MipSize)) return false;

        var info = AddrLib.CubeLevel(d.TileMode, (uint)format.Bits, d.Width, BASE_MIP, true);
        return info.Pitch == d.Pitch && info.Size <= d.ImageSize &&
            ((ulong)d.Image + d.ImageSize <= d.MipPtr || (ulong)d.MipPtr + d.MipSize <= d.Image);
    }

    private static int _CubeLevels(SurfaceDesc d, GlFormat format, uint texture, Span<SurfaceDesc> mips, int level, uint minimumOffset)
    {
        if (level >= mips.Length) return level;

        var edge = ShiftRight(d.Width, level);
        if (edge == 0) return level;

        var offset = level == MIP_LEVELS ? BASE_MIP : d.MipOffset(texture, level);
        if (offset < minimumOffset || offset >= d.MipSize) return level;

        var info = AddrLib.CubeLevel(d.TileMode, (uint)format.Bits, d.Width, (uint)level, format.Compressed);
        if (info.Size > d.MipSize - offset) return level;

        mips[level] = d with { Image = d.MipPtr + offset, ImageSize = (uint)info.Size, Width = edge, Height = edge, Pitch = info.Pitch, TileMode = info.TileMode };
        return _CubeLevels(d, format, texture, mips, level + 1, offset + (uint)info.Size);
    }

    private static void _UploadCubeMips(GlSurface s, ReadOnlySpan<SurfaceDesc> mips, int level)
    {
        if (level >= mips.Length) return;

        _Upload(s, mips[level], level);
        _UploadCubeMips(s, mips, level + 1);
    }

    private static void _Upload(GlSurface s, SurfaceDesc d, int level)
    {
        var t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        var fmt = s.Fmt;
        var layout = new SurfaceLayout(d, fmt);
        var sliceSize = layout.SliceSize;
        var total = sliceSize * (int)s.Layers;
        if (d.TileMode is not (0 or LINEAR_ALIGNED or MICRO_THIN or MACRO_THIN or LINEAR_SPECIAL)) _Warn(string.Format(TILE_MODE, d.TileMode));
        fixed (byte* dst = _StagingBuffer(total))
        {
            var upload = new SurfaceUpload(layout, d, dst);
            PixelTraversal.Apply(ref upload, FIRST_LAYER, (int)s.Layers);

            Gl.PixelStorei(Gl.UNPACK_ALIGNMENT, BYTE_ALIGNMENT);
            if (s.Target is Gl.TEXTURE_2D)
            {
                if (fmt.Compressed) Gl.CompressedTextureSubImage2D(s.Tex, level, ORIGIN_X, ORIGIN_Y, (int)d.Width, (int)d.Height, fmt.Internal, sliceSize, dst);
                else Gl.TextureSubImage2D(s.Tex, level, ORIGIN_X, ORIGIN_Y, (int)d.Width, (int)d.Height, fmt.Format, fmt.Type, dst);
            }
            else
            {
                if (fmt.Compressed) Gl.CompressedTextureSubImage3D(s.Tex, level, ORIGIN_X, ORIGIN_Y, FIRST_LAYER, (int)d.Width, (int)d.Height, (int)s.Layers, fmt.Internal, total, dst);
                else Gl.TextureSubImage3D(s.Tex, level, ORIGIN_X, ORIGIN_Y, FIRST_LAYER, (int)d.Width, (int)d.Height, (int)s.Layers, fmt.Format, fmt.Type, dst);
            }
        }

        Renderer.Stats.Uploads++;
        Renderer.Stats.UploadTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
    }

    public static void WriteBack(GlSurface s, SurfaceDesc d, uint slice)
    {
        if (s.IsDepth || d.Image == 0) return;

        var fmt = s.Fmt;
        var layout = new SurfaceLayout(d, fmt);
        if (layout.Width * layout.Height > READBACK_EDGE * READBACK_EDGE) return;

        var sliceSize = layout.SliceSize;
        var z = s.Layers > SINGLE_LAYER ? slice : FIRST_LAYER;
        fixed (byte* src = _StagingBuffer(sliceSize))
        {
            Gl.PixelStorei(Gl.PACK_ALIGNMENT, BYTE_ALIGNMENT);
            if (fmt.Compressed) Gl.GetCompressedTextureSubImage(s.Tex, BASE_MIP, ORIGIN_X, ORIGIN_Y, (int)z, (int)d.Width, (int)d.Height, READBACK_DEPTH, sliceSize, src);
            else Gl.GetTextureSubImage(s.Tex, BASE_MIP, ORIGIN_X, ORIGIN_Y, (int)z, (int)d.Width, (int)d.Height, READBACK_DEPTH, fmt.Format, fmt.Type, sliceSize, src);

            var rows = new SurfaceRows(layout, d.Swizzle, d.ImageSize, M.Base + d.Image, src, z, true);
            PixelTraversal.Apply(ref rows, FIRST_ROW, (int)layout.Height);
        }

        if (fmt.Compressed && s.Layers == SINGLE_LAYER && d.ImageSize >= MIN_BYTES)
        {
            RANGES.RecordWriteBack(s, d.ImageSize);
            s.ContentHash = _SampleHash(d);
        }

        Renderer.Stats.WriteBacks++;
    }
}
