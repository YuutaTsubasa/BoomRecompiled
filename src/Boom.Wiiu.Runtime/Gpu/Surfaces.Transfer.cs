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

    private static void _Upload(GlSurface s, SurfaceDesc d)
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
                if (fmt.Compressed) Gl.CompressedTextureSubImage2D(s.Tex, BASE_MIP, ORIGIN_X, ORIGIN_Y, (int)d.Width, (int)d.Height, fmt.Internal, sliceSize, dst);
                else Gl.TextureSubImage2D(s.Tex, BASE_MIP, ORIGIN_X, ORIGIN_Y, (int)d.Width, (int)d.Height, fmt.Format, fmt.Type, dst);
            }
            else
            {
                if (fmt.Compressed) Gl.CompressedTextureSubImage3D(s.Tex, BASE_MIP, ORIGIN_X, ORIGIN_Y, FIRST_LAYER, (int)d.Width, (int)d.Height, (int)s.Layers, fmt.Internal, total, dst);
                else Gl.TextureSubImage3D(s.Tex, BASE_MIP, ORIGIN_X, ORIGIN_Y, FIRST_LAYER, (int)d.Width, (int)d.Height, (int)s.Layers, fmt.Format, fmt.Type, dst);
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

        Renderer.Stats.WriteBacks++;
    }
}
