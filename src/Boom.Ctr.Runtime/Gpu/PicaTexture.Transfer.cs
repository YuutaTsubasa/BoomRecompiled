using static BitHelper;
namespace Boom.Ctr.Gpu;

public static partial class PicaTexture
{

    public static int TransferBytes(uint f) => f switch { RGBA8 => RGBA_BYTES, RGB8 => RGB_BYTES, _ => SHORT_BYTES };

    public static (byte R, byte G, byte B, byte A) ReadPixel(uint f, uint a) => f switch
    {
        RGBA8 => ((byte)M.R8(a + RED_OFFSET), (byte)M.R8(a + GREEN_OFFSET), (byte)M.R8(a + 1), (byte)M.R8(a)),
        RGB8 => ((byte)M.R8(a + GREEN_OFFSET), (byte)M.R8(a + 1), (byte)M.R8(a), OPAQUE),
        TRANSFER_565 => _Rgb565(M.R16(a)),
        TRANSFER_5A1 => _Rgb5A1(M.R16(a)),
        _ => _Rgba4(M.R16(a)),
    };

    public static void WritePixel(uint f, uint a, byte r, byte g, byte b, byte al)
    {
        switch (f)
        {
            case RGBA8: M.W8(a, al); M.W8(a + 1, b); M.W8(a + GREEN_OFFSET, g); M.W8(a + RED_OFFSET, r); break;
            case RGB8: M.W8(a, b); M.W8(a + 1, g); M.W8(a + GREEN_OFFSET, r); break;
            case TRANSFER_565: M.W16(a, (ushort)Combine(Combine(ShiftLeft(ShiftRight(r, REDUCE_5), RED_5), ShiftLeft(ShiftRight(g, REDUCE_6), GREEN_6)), ShiftRight(b, REDUCE_5))); break;
            case TRANSFER_5A1: M.W16(a, (ushort)Combine(Combine(Combine(ShiftLeft(ShiftRight(r, REDUCE_5), RED_5), ShiftLeft(ShiftRight(g, REDUCE_5), GREEN_5)), ShiftLeft(ShiftRight(b, REDUCE_5), BLUE_5)), al >= ALPHA_THRESHOLD ? FLAG : CLEAR)); break;
            default: M.W16(a, (ushort)Combine(Combine(Combine(ShiftLeft(ShiftRight(r, NIBBLE_BITS), RED_4), ShiftLeft(ShiftRight(g, NIBBLE_BITS), GREEN_4)), ShiftLeft(ShiftRight(b, NIBBLE_BITS), BLUE_4)), ShiftRight(al, NIBBLE_BITS))); break;
        }
    }

    public static uint ColorToTransfer(uint colorFormat) => colorFormat switch
    {
        RGB8 => RGB8,
        RGB5A1 => TRANSFER_5A1,
        RGB565 => TRANSFER_565,
        RGBA4 => RGBA4,
        _ => RGBA8
    };

    public static uint TiledOffset(int x, int y, int width, int bytesPerPixel) =>
        (uint)(((Without(y, TILE_MASK) * width) + Without(x, TILE_MASK) * TILE_SIDE + Morton(x, y)) * bytesPerPixel);
}
