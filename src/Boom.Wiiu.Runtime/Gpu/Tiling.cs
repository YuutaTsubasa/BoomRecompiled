using static BitHelper;

namespace Boom.Wiiu.Gpu;

internal static class Tiling
{
    private const int HALFWORD_BITS = 16, DOUBLEWORD_BITS = 64, QUADWORD_BITS = 128, THIRD_BIT = 2;
    private const int LINEAR_ALIGNED = 1, LINEAR_SPECIAL = 0x10, MICRO_THIN = 2, MICRO_THICK = 3;
    private const int MICRO_PIXELS = 64, ROUND_UP = 7;
    private const uint MICRO_MASK = 7u;
    private const int FIFTH_BIT = 4, SIXTH_BIT = 5, FOURTH_BIT = 3, MACRO_THIN = 4, SECOND_BIT = 1;
    private const int VOLUME_THIN = 12;
    private const uint ROTATE_ONCE = 1u, NO_ROTATION = 0u;
    private const int BIT = 1, BANK_MASK = 3, MACRO_THICK = 7, BANK_SWAPPED_THICK = 11, VOLUME_THICK = 13;
    private const int VOLUME_BANK_SWAPPED_THICK = 15, THICKNESS_SHIFT = 2, MICRO_EDGE = 8, THIN2 = 5;
    private const int SWAPPED_THIN2 = 9, ASPECT_2 = 2, THIN4 = 6, SWAPPED_THIN4 = 10, ASPECT_4 = 4;
    private const int MIN_TILES = 1, BYTE_BITS = 8;
    private const ulong GROUP_MASK = 0xFFul;
    private const int CHANNEL_BITS = 3, LOW_BYTE = 0xFF, BANK_SHIFT = 9, PIPE_SHIFT = 8;

    private const uint TEXTURE_ONLY = 1;

    // GX2CopySurface uploads texture-only linear buffers into tiled images.
    // A tiled writer left at the staging address belongs to a previous allocation.
    internal static bool ReplacesTiledWriter(uint sourceMode, uint sourceUse, uint writerMode) =>
        sourceMode == LINEAR_SPECIAL && sourceUse == TEXTURE_ONLY && writerMode is >= MICRO_THIN and < LINEAR_SPECIAL;

    private static uint _PixelIndex(uint x, uint y, uint bpp, bool depth)
    {
        uint x0 = Mask(x, BIT), x1 = Extract(x, SECOND_BIT, BIT), x2 = Extract(x, THIRD_BIT, BIT);
        uint y0 = Mask(y, BIT), y1 = Extract(y, SECOND_BIT, BIT), y2 = Extract(y, THIRD_BIT, BIT);
        if (depth) return _Pack(x0, y0, x1, y1, x2, y2);

        return bpp switch
        {
            BYTE_BITS => _Pack(x0, x1, x2, y1, y0, y2),
            HALFWORD_BITS => _Pack(x0, x1, x2, y0, y1, y2),
            DOUBLEWORD_BITS => _Pack(x0, y0, x1, x2, y1, y2),
            QUADWORD_BITS => _Pack(y0, x0, x1, x2, y1, y2),
            _ => _Pack(x0, x1, y0, x2, y1, y2),
        };
    }

    private static uint _Pack(uint b0, uint b1, uint b2, uint b3, uint b4, uint b5)
    {
        var low = Combine(b0, ShiftLeft(b1, SECOND_BIT));
        var middle = Combine(ShiftLeft(b2, THIRD_BIT), ShiftLeft(b3, FOURTH_BIT));
        var high = Combine(ShiftLeft(b4, FIFTH_BIT), ShiftLeft(b5, SIXTH_BIT));
        return Combine(low, Combine(middle, high));
    }

    public static ulong Offset(uint x, uint y, uint slice, uint bpp, uint pitch, uint height, uint tileMode, uint swizzle, bool depth)
    {
        if (tileMode is 0 or LINEAR_ALIGNED or LINEAR_SPECIAL)
            return ((ulong)slice * height * pitch + (ulong)y * pitch + x) * bpp / BYTE_BITS;

        var pixelIndex = _PixelIndex(x, y, bpp, depth);
        if (tileMode is MICRO_THIN or MICRO_THICK)
        {
            var microTileBytes = MICRO_PIXELS * bpp / BYTE_BITS;
            var microTilesPerRow = Math.Max(MIN_TILES, pitch / MICRO_EDGE);
            var microSliceBytes = (ulong)pitch * Without(height + ROUND_UP, MICRO_MASK) * bpp / BYTE_BITS;
            return (x / MICRO_EDGE + (ulong)(y / MICRO_EDGE) * microTilesPerRow) * microTileBytes + microSliceBytes * slice + bpp * pixelIndex / BYTE_BITS;
        }

        const uint numPipes = 2, numBanks = 4;
        var elemOffset = (ulong)(bpp * pixelIndex / BYTE_BITS);
        var pipe = Mask(Xor(ShiftRight(y, FOURTH_BIT), ShiftRight(x, FOURTH_BIT)), BIT);
        var bankLow = Mask(Xor(ShiftRight(y, FIFTH_BIT), ShiftRight(x, FIFTH_BIT)), BIT);
        var bankHigh = Mask(Xor(ShiftRight(y, SIXTH_BIT), ShiftRight(x, FOURTH_BIT)), BIT);
        var bank = Combine(bankLow, ShiftLeft(bankHigh, SECOND_BIT));
        var bankPipe = pipe + numPipes * bank;
        var rotation = tileMode switch
        {
            >= MACRO_THIN and <= MACRO_THICK => numPipes * (ShiftRight(numBanks, SECOND_BIT) - 1),
            >= VOLUME_THIN => ROTATE_ONCE,
            _ => NO_ROTATION,
        };
        var pipeSwizzle = Extract(swizzle, PIPE_SHIFT, BIT);
        var bankSwizzle = Extract(swizzle, BANK_SHIFT, BANK_MASK);
        var sw = pipeSwizzle + numPipes * bankSwizzle;
        var sliceIn = tileMode is MACRO_THICK or BANK_SWAPPED_THICK or VOLUME_THICK or VOLUME_BANK_SWAPPED_THICK ? ShiftRight(slice, THICKNESS_SHIFT) : slice;
        bankPipe = Xor(bankPipe, sw + sliceIn * rotation);
        bankPipe %= numPipes * numBanks;
        pipe = bankPipe % numPipes;
        bank = bankPipe / numPipes;

        uint macroTilePitch = MICRO_EDGE * numBanks, macroTileHeight = MICRO_EDGE * numPipes;
        if (tileMode is THIN2 or SWAPPED_THIN2) { macroTilePitch /= ASPECT_2; macroTileHeight *= ASPECT_2; }
        else if (tileMode is THIN4 or SWAPPED_THIN4) { macroTilePitch /= ASPECT_4; macroTileHeight *= ASPECT_4; }

        var alignedHeight = (height + macroTileHeight - 1) / macroTileHeight * macroTileHeight;
        var sliceBytes = (ulong)alignedHeight * pitch * bpp / BYTE_BITS;
        var sliceOffset = sliceBytes * slice;
        var macroTilesPerRow = Math.Max(MIN_TILES, pitch / macroTilePitch);
        var macroTileBytes = (ulong)bpp * macroTileHeight * macroTilePitch / BYTE_BITS;
        var macroTileOffset = (x / macroTilePitch + (ulong)macroTilesPerRow * (y / macroTileHeight)) * macroTileBytes;
        var total = elemOffset + ShiftRight(macroTileOffset + sliceOffset, CHANNEL_BITS);
        var high = ShiftLeft(Without(total, GROUP_MASK), CHANNEL_BITS);
        var low = Mask(total, LOW_BYTE);
        return Combine(Combine(Combine(ShiftLeft((ulong)bank, BANK_SHIFT), ShiftLeft((ulong)pipe, PIPE_SHIFT)), low), high);
    }
}
