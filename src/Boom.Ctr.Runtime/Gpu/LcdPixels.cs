using static BitHelper;

namespace Boom.Ctr.Gpu;

internal static class LcdPixels
{
    private readonly record struct Rows(uint Source, uint Destination, int Pitch, bool Packed) : IPixelVisitor
    {
        public void Visit(int y)
        {
            var stride = Packed ? PACKED_BYTES : BGR_BYTES;
            var row = new Pixels(Source, Destination + (uint)(y * HEIGHT * stride), Pitch, y, Packed);
            PixelTraversal.Apply(ref row, FIRST, HEIGHT);
        }
    }

    private readonly record struct Pixels(uint Source, uint Destination, int Pitch, int Y, bool Packed) : IPixelVisitor
    {
        public void Visit(int x)
        {
            var rgba = M.R32(Source + PicaTexture.TiledOffset(x, Y, Pitch, RGBA_BYTES));
            if (Packed)
            {
                M.W16(Destination + (uint)(x * PACKED_BYTES), _Rgb565(rgba));
                return;
            }

            var at = Destination + (uint)(x * BGR_BYTES);
            M.W16(at, (ushort)ShiftRight(rgba, ALPHA_BITS));
            M.W8(at + RED_OFFSET, (byte)ShiftRight(rgba, RED_SHIFT));
        }
    }

    internal const uint RGB_TRANSFER = 0x1000, RAW_TRANSFER = 0x1004, PACKED_TRANSFER = 0x2004;
    internal const int HEIGHT = 240, TOP_WIDTH = 400, TOUCH_WIDTH = 320;
    private const int PADDED_HEIGHT = 256, PADDED_WIDTH = 512, FIRST = 0;
    private const int RGBA_BYTES = sizeof(uint), PACKED_BYTES = sizeof(ushort), BGR_BYTES = 3;
    private const int RED_OFFSET = 2, ALPHA_BITS = 8, RED_SHIFT = 24;
    private const int RED_TO_565 = 16, GREEN_TO_565 = 13, BLUE_TO_565 = 11;
    private const uint RED_MASK = 0xf800, GREEN_MASK = 0x07e0, BLUE_MASK = 0x001f;

    internal static bool TryCopy(uint src, uint dst, uint inW, uint inH, uint outW, uint outH, uint flags)
    {
        if (M.CHECKED || !BitConverter.IsLittleEndian || outW != HEIGHT || outH is not (TOP_WIDTH or TOUCH_WIDTH)) return false;

        var supported = (flags, inW, inH) is (RGB_TRANSFER or RAW_TRANSFER, HEIGHT, TOP_WIDTH)
            or (PACKED_TRANSFER, PADDED_HEIGHT, PADDED_WIDTH);
        if (!supported) return false;

        var packed = flags == PACKED_TRANSFER;
        var inputBytes = inW * inH * RGBA_BYTES;
        var outputBytes = outW * outH * (uint)(packed ? PACKED_BYTES : BGR_BYTES);
        if (!_Fits(src, inputBytes) || !_Fits(dst, outputBytes)) return false;

        if ((ulong)src + inputBytes > dst && (ulong)dst + outputBytes > src) return false;

        var rows = new Rows(src, dst, (int)inW, packed);
        PixelTraversal.Apply(ref rows, FIRST, (int)outH);
        return true;
    }

    private static bool _Fits(uint address, uint size)
    {
        var region = M.Region(address);
        return (ulong)address + size <= (ulong)region.Start + region.Size;
    }

    private static ushort _Rgb565(uint rgba) => (ushort)Combine(
        Combine(Mask(ShiftRight(rgba, RED_TO_565), RED_MASK), Mask(ShiftRight(rgba, GREEN_TO_565), GREEN_MASK)),
        Mask(ShiftRight(rgba, BLUE_TO_565), BLUE_MASK));
}
