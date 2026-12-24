using static BitHelper;
namespace Boom.Ctr.Gpu;

public static class PicaTexture
{

    private readonly ref struct TextureRows(ReadOnlySpan<byte> src, Span<byte> rgba, uint format, int bits, int w, int h) : IPixelVisitor
    {
        private readonly Span<byte> _rgba = rgba;
        private readonly ReadOnlySpan<byte> _src = src;
        public void Visit(int y)
        {
            var row = new TextureRow(_src, _rgba, format, bits, Without(y, TILE_MASK) * w, y, (h - 1 - y) * w);
            PixelTraversal.Apply(ref row, ORIGIN, w);
        }
    }

    private readonly ref struct TextureRow(ReadOnlySpan<byte> src, Span<byte> rgba, uint format, int bits,
        int tileRow, int y, int glRow) : IPixelVisitor
    {
        private readonly Span<byte> _rgba = rgba;
        private readonly ReadOnlySpan<byte> _src = src;
        public void Visit(int x)
        {
            var texel = tileRow + Without(x, TILE_MASK) * TILE_SIDE + Morton(x, y);
            _Texel(_src, format, texel, bits, _rgba.Slice((glRow + x) * RGBA_BYTES, RGBA_BYTES));
        }
    }

    private readonly ref struct EtcBlocks(ReadOnlySpan<byte> src, Span<byte> rgba, bool alpha, int blockSize,
        int w, int h, int columns) : IPixelVisitor
    {
        private readonly Span<byte> _rgba = rgba;
        private readonly ReadOnlySpan<byte> _src = src;
        public void Visit(int index)
        {
            var tile = index / BLOCKS_PER_TILE;
            var sub = index % BLOCKS_PER_TILE;
            var offset = index * blockSize;
            ulong alphas = alpha ? BitConverter.ToUInt64(_src.Slice(offset, WORD_BYTES)) : ulong.MaxValue;
            var block = BitConverter.ToUInt64(_src.Slice(offset + (alpha ? WORD_BYTES : ORIGIN), WORD_BYTES));
            var bx = tile % columns * TILE_SIDE + Mask(sub, FLAG) * BLOCK_SIDE;
            var by = tile / columns * TILE_SIDE + ShiftRight(sub, BLOCK_ROW_SHIFT) * BLOCK_SIDE;
            var pixels = new EtcPixels(_rgba, alpha, alphas, block, bx, by, w, h);
            PixelTraversal.Apply(ref pixels, ORIGIN, PIXELS_PER_BLOCK);
        }
    }

    private readonly ref struct EtcPixels(Span<byte> rgba, bool alpha, ulong alphas, ulong block,
        int bx, int by, int w, int h) : IPixelVisitor
    {
        private readonly Span<byte> _rgba = rgba;
        public void Visit(int index)
        {
            int x = index / BLOCK_SIDE, y = index % BLOCK_SIDE;
            int px = bx + x, py = by + y;
            if (px >= w || py >= h) return;

            var c = _EtcTexel(block, x, y);
            var d = ((h - 1 - py) * w + px) * RGBA_BYTES;
            _rgba[d] = c.R;
            _rgba[d + 1] = c.G;
            _rgba[d + BLUE] = c.B;
            _rgba[d + ALPHA] = alpha ? _E4((int)Extract(alphas, NIBBLE_BITS * index, NIBBLE_MASK)) : OPAQUE;
        }
    }

    private const int FLIP_BIT = 32, DIFFERENTIAL_BIT = 33, HALF_BLOCK = 2, SECOND_TABLE = 34;
    private const int FIRST_TABLE = 37, TABLE_MASK = 7, BASE_RED = 59, BASE_GREEN = 51, BASE_BLUE = 43;
    private const int DELTA_RED = 56, DELTA_GREEN = 48, DELTA_BLUE = 40, DELTA_MASK = 7, SECOND_RED = 56;
    private const int FIRST_RED = 60, SECOND_GREEN = 48, FIRST_GREEN = 52, SECOND_BLUE = 40, FIRST_BLUE = 44;
    private const int SIGN_PLANE = 16, SIGN_THRESHOLD = 4, SIGN_RANGE = 8, REDUCE_6 = 2, REDUCE_5 = 3;

    private const int TILE_SIDE = 8, TILE_MASK = 7, BLOCK_SIDE = 4, PIXELS_PER_BLOCK = 16;
    private const int BLOCKS_PER_TILE = 4, BLOCK_ROW_SHIFT = 1, WORD_BYTES = 8, ORIGIN = 0;
    private const int FLAG = 1, GREEN = 1, BLUE = 2, ALPHA = 3, GREEN_OFFSET = 2, RED_OFFSET = 3;
    private const int RGBA_BYTES = 4, RGB_BYTES = 3, SHORT_BYTES = 2, BYTE_BITS = 8, NIBBLE_BITS = 4;
    private const int NIBBLE_MASK = 15, MASK_5 = 31, MASK_6 = 63, MIN_BYTES = 1;
    private const int RGBA_BITS = 32, RGB_BITS = 24, SHORT_BITS = 16;
    private const byte OPAQUE = 255, CLEAR = 0;
    private const int RGBA8 = 0, RGB8 = 1, RGB5A1 = 2, RGB565 = 3, RGBA4 = 4, IA8 = 5, RG8 = 6;
    private const int I8 = 7, A8 = 8, IA4 = 9, I4 = 0xA, A4 = 0xB, ETC1 = 0xC, ETC1A4 = 0xD;
    private const int TRANSFER_565 = 2, TRANSFER_5A1 = 3;
    private const int RED_5 = 11, GREEN_6 = 5, GREEN_5 = 6, BLUE_5 = 1;
    private const int RED_4 = 12, GREEN_4 = 8, BLUE_4 = 4, ALPHA_THRESHOLD = 128;
    private const int REPLICATE_4 = 17, EXPAND_5 = 3, REPEAT_5 = 2, EXPAND_6 = 2, REPEAT_6 = 4;
    private static readonly int[] X_LUT = [0x00, 0x01, 0x04, 0x05, 0x10, 0x11, 0x14, 0x15];
    private static readonly int[] Y_LUT = [0x00, 0x02, 0x08, 0x0A, 0x20, 0x22, 0x28, 0x2A];

    public static int Morton(int x, int y) => X_LUT[Mask(x, TILE_MASK)] + Y_LUT[Mask(y, TILE_MASK)];

    public static int Bits(uint format) => format switch
    {
        RGBA8 => RGBA_BITS,
        RGB8 => RGB_BITS,
        I8 or A8 or IA4 or ETC1A4 => BYTE_BITS,
        I4 or A4 or ETC1 => NIBBLE_BITS,
        _ => SHORT_BITS,
    };

    public static int Size(uint format, int w, int h) => w * h * Bits(format) / BYTE_BITS;

    public static void Decode(ReadOnlySpan<byte> src, uint format, int w, int h, Span<byte> rgba)
    {
        if (format is ETC1 or ETC1A4) { _DecodeEtc(src, format == ETC1A4, w, h, rgba); return; }

        var bits = Bits(format);
        var rows = new TextureRows(src, rgba, format, bits, w, h);
        PixelTraversal.Apply(ref rows, ORIGIN, h);
    }

    private static void _Texel(ReadOnlySpan<byte> s, uint format, int texel, int bits, Span<byte> d)
    {
        var a = texel * bits / BYTE_BITS;
        if (a + Math.Max(MIN_BYTES, bits / BYTE_BITS) > s.Length) { d.Clear(); return; }

        switch (format)
        {
            case RGBA8: d[0] = s[a + RED_OFFSET]; d[GREEN] = s[a + GREEN_OFFSET]; d[BLUE] = s[a + 1]; d[ALPHA] = s[a]; break;
            case RGB8: d[0] = s[a + GREEN_OFFSET]; d[GREEN] = s[a + 1]; d[BLUE] = s[a]; d[ALPHA] = OPAQUE; break;
            case RGB5A1:
            case RGB565:
            case RGBA4:
                var word = (uint)Combine(s[a], ShiftLeft(s[a + 1], BYTE_BITS));
                (d[0], d[GREEN], d[BLUE], d[ALPHA]) = format switch
                {
                    RGB5A1 => _Rgb5A1(word),
                    RGB565 => _Rgb565(word),
                    _ => _Rgba4(word)
                };
                break;
            case IA8: d[0] = d[GREEN] = d[BLUE] = s[a + 1]; d[ALPHA] = s[a]; break;
            case RG8: d[0] = s[a + 1]; d[GREEN] = s[a]; d[BLUE] = CLEAR; d[ALPHA] = OPAQUE; break;
            case I8: d[0] = d[GREEN] = d[BLUE] = s[a]; d[ALPHA] = OPAQUE; break;
            case A8: d[0] = d[GREEN] = d[BLUE] = CLEAR; d[ALPHA] = s[a]; break;
            case IA4: d[0] = d[GREEN] = d[BLUE] = _E4(ShiftRight(s[a], NIBBLE_BITS)); d[ALPHA] = _E4(Mask(s[a], NIBBLE_MASK)); break;
            case I4: { var n = HasAny(texel, FLAG) ? ShiftRight(s[a], NIBBLE_BITS) : Mask(s[a], NIBBLE_MASK); d[0] = d[GREEN] = d[BLUE] = _E4(n); d[ALPHA] = OPAQUE; break; }
            case A4: { var n = HasAny(texel, FLAG) ? ShiftRight(s[a], NIBBLE_BITS) : Mask(s[a], NIBBLE_MASK); d[0] = d[GREEN] = d[BLUE] = CLEAR; d[ALPHA] = _E4(n); break; }
            default: d.Clear(); break;
        }
    }

    private static byte _E4(int v) => (byte)(v * REPLICATE_4);
    private static byte _E5(int v) => (byte)Combine(ShiftLeft(v, EXPAND_5), ShiftRight(v, REPEAT_5));
    private static byte _E6(int v) => (byte)Combine(ShiftLeft(v, EXPAND_6), ShiftRight(v, REPEAT_6));

    private static readonly int[,] ETC_MODIFIERS =
    {
        { 2, 8 }, { 5, 17 }, { 9, 29 }, { 13, 42 }, { 18, 60 }, { 24, 80 }, { 33, 106 }, { 47, 183 },
    };

    private static void _DecodeEtc(ReadOnlySpan<byte> src, bool alpha, int w, int h, Span<byte> rgba)
    {
        var blockSize = alpha ? WORD_BYTES + WORD_BYTES : WORD_BYTES;
        var columns = (w + TILE_MASK) / TILE_SIDE;
        var rows = (h + TILE_MASK) / TILE_SIDE;
        var blocks = new EtcBlocks(src, rgba, alpha, blockSize, w, h, columns);
        PixelTraversal.Apply(ref blocks, ORIGIN, Math.Min(src.Length / blockSize, rows * columns * BLOCKS_PER_TILE));
    }

    private static (byte R, byte G, byte B) _EtcTexel(ulong block, int x, int y)
    {
        var flip = Extract(block, FLIP_BIT, FLAG) != 0;
        var diff = Extract(block, DIFFERENTIAL_BIT, FLAG) != 0;
        var second = flip ? y >= HALF_BLOCK : x >= HALF_BLOCK;
        var table = (int)Extract(block, second ? SECOND_TABLE : FIRST_TABLE, TABLE_MASK);
        int r, g, b;
        if (diff)
        {
            int r1 = (int)Extract(block, BASE_RED, MASK_5), g1 = (int)Extract(block, BASE_GREEN, MASK_5), b1 = (int)Extract(block, BASE_BLUE, MASK_5);
            if (second)
            {
                r1 += _Sign3((int)Extract(block, DELTA_RED, DELTA_MASK));
                g1 += _Sign3((int)Extract(block, DELTA_GREEN, DELTA_MASK));
                b1 += _Sign3((int)Extract(block, DELTA_BLUE, DELTA_MASK));
            }

            r = _E5(Mask(r1, MASK_5)); g = _E5(Mask(g1, MASK_5)); b = _E5(Mask(b1, MASK_5));
        }
        else
        {
            r = _E4((int)Extract(block, second ? SECOND_RED : FIRST_RED, NIBBLE_MASK));
            g = _E4((int)Extract(block, second ? SECOND_GREEN : FIRST_GREEN, NIBBLE_MASK));
            b = _E4((int)Extract(block, second ? SECOND_BLUE : FIRST_BLUE, NIBBLE_MASK));
        }

        var i = x * BLOCK_SIDE + y;
        var msb = (int)Extract(block, SIGN_PLANE + i, FLAG);
        var lsb = (int)Extract(block, i, FLAG);
        var m = ETC_MODIFIERS[table, lsb];
        if (msb != 0) m = -m;
        return (_Clamp(r + m), _Clamp(g + m), _Clamp(b + m));
    }

    private static int _Sign3(int v) => v >= SIGN_THRESHOLD ? v - SIGN_RANGE : v;
    private static byte _Clamp(int v) => (byte)Math.Clamp(v, CLEAR, OPAQUE);

    public static int TransferBytes(uint f) => f switch { RGBA8 => RGBA_BYTES, RGB8 => RGB_BYTES, _ => SHORT_BYTES };

    public static (byte R, byte G, byte B, byte A) ReadPixel(uint f, uint a) => f switch
    {
        RGBA8 => ((byte)M.R8(a + RED_OFFSET), (byte)M.R8(a + GREEN_OFFSET), (byte)M.R8(a + 1), (byte)M.R8(a)),
        RGB8 => ((byte)M.R8(a + GREEN_OFFSET), (byte)M.R8(a + 1), (byte)M.R8(a), OPAQUE),
        TRANSFER_565 => _Rgb565(M.R16(a)),
        TRANSFER_5A1 => _Rgb5A1(M.R16(a)),
        _ => _Rgba4(M.R16(a)),
    };

    private static (byte, byte, byte, byte) _Rgb565(uint p) => (_E5((int)ShiftRight(p, RED_5)), _E6((int)Extract(p, GREEN_6, MASK_6)), _E5((int)Mask(p, MASK_5)), OPAQUE);
    private static (byte, byte, byte, byte) _Rgb5A1(uint p) => (_E5((int)ShiftRight(p, RED_5)), _E5((int)Extract(p, GREEN_5, MASK_5)), _E5((int)Extract(p, BLUE_5, MASK_5)), (byte)(Mask(p, FLAG) * OPAQUE));
    private static (byte, byte, byte, byte) _Rgba4(uint p) => (_E4((int)ShiftRight(p, RED_4)), _E4((int)Extract(p, GREEN_4, NIBBLE_MASK)), _E4((int)Extract(p, BLUE_4, NIBBLE_MASK)), _E4((int)Mask(p, NIBBLE_MASK)));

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
