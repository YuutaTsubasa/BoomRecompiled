using static BitHelper;
using System.Numerics;

namespace Boom.Wiiu.Gpu;

internal static class AddrLib
{
    public readonly record struct Level(uint Pitch, uint Height, uint Slices, ulong Size, uint BaseAlign, uint TileMode);

    private const int MACRO_LAST = 15, MACRO_FIRST = 4, BANK_3D_THICK = 15, TILED_3D_THICK = 13;
    private const int BANK_2D_THICK = 11, TILED_2D_THICK = 7, MICRO_THICK = 3, NARROW_HEIGHT = 32;
    private const int NARROW_WIDTH = 16, NARROW_BANK = 9, NARROW_2D = 5, TALL_HEIGHT = 64;
    private const int TALL_WIDTH = 8, TALL_BANK = 10, TALL_2D = 6, STANDARD_HEIGHT = 16;
    private const int STANDARD_WIDTH = 32, MIN_EXTENT = 1, LOG_BYTE_BITS = 3, ROUND_TO_BYTE = 7;
    private const int LOG_MICRO_PIXELS = 6, MIN_FACTOR = 1, MIN_THICKNESS = 1, MICRO_THIN = 2;
    private const int THICK_SLICES = 4, RGB_CHANNELS = 3, RGB32_BITS = 96, RGB16_BITS = 48;
    private const int RGB8_BITS = 24, LINEAR = 0x10, MONO_BITS = 1, NO_ALIGNMENT = 1, BYTE_BITS = 8;
    private const int LINEAR_ALIGNED = 1, DEPTH_ALIGNMENT = 8, MICRO_HEIGHT = 8, MICRO_PIXELS = 64;
    private const int BLOCK_EDGE = 4, BLOCK_PADDING = 3;
    private const uint THIN = 1u, THICK = 4u, MICRO_THIN_MODE = 2u, MICRO_THICK_MODE = 3u;
    private const uint LINEAR_PITCH = 1u, MONO_PITCH = 8u, MIN_LINEAR_PITCH = 64u, MICRO_PITCH = 8u;

    private const uint PIPE_INTERLEAVE = 256, PIPES = 2, BANKS = 4;

    private static bool _IsMacro(uint tm) => tm is >= MACRO_FIRST and <= MACRO_LAST;
    private static uint _Thickness(uint tm) => tm is MICRO_THICK or TILED_2D_THICK or BANK_2D_THICK or TILED_3D_THICK or BANK_3D_THICK ? THICK : THIN;

    private static (uint W, uint H) _MacroTileDims(uint tm) => tm switch
    {
        NARROW_2D or NARROW_BANK => (NARROW_WIDTH, NARROW_HEIGHT),
        TALL_2D or TALL_BANK => (TALL_WIDTH, TALL_HEIGHT),
        _ => (STANDARD_WIDTH, STANDARD_HEIGHT),
    };

    public static uint MipTileMode(uint baseMode, uint bpp, uint level, uint width, uint height, uint slices)
    {
        var mode = baseMode;
        if (level == 0 || !_IsMacro(mode)) return mode;

        width = BitOperations.RoundUpToPowerOf2(Math.Max(MIN_EXTENT, width));
        height = BitOperations.RoundUpToPowerOf2(Math.Max(MIN_EXTENT, height));
        var thickness = _Thickness(mode);
        var microTileBytes = ShiftRight(bpp * ShiftLeft(thickness, LOG_MICRO_PIXELS) + ROUND_TO_BYTE, LOG_BYTE_BITS);
        var widthAlignFactor = microTileBytes < PIPE_INTERLEAVE ? Math.Max(MIN_FACTOR, PIPE_INTERLEAVE / microTileBytes) : MIN_FACTOR;
        var (mtw, mth) = _MacroTileDims(mode);
        if (width < widthAlignFactor * mtw || height < mth) mode = thickness > MIN_THICKNESS ? MICRO_THICK_MODE : MICRO_THIN_MODE;
        if (mode == MICRO_THICK && slices < THICK_SLICES) mode = MICRO_THIN;
        return mode;
    }

    public static Level CubeLevel(uint baseMode, uint bits, uint edge, uint level, bool compressed)
    {
        const uint faces = 6;
        var (w, h) = LevelElements(edge, edge, level, compressed);
        var tile = MipTileMode(baseMode, bits, level, w, h, faces);
        return Compute(tile, bits, w, h, faces, false);
    }

    public static Level Compute(uint tileMode, uint bpp, uint width, uint height, uint slices, bool depth)
    {
        width = Math.Max(MIN_EXTENT, width);
        height = Math.Max(MIN_EXTENT, height);
        slices = Math.Max(MIN_EXTENT, slices);
        if (bpp is RGB8_BITS or RGB16_BITS or RGB32_BITS) bpp /= RGB_CHANNELS;
        switch (tileMode)
        {
            case 0 or LINEAR:
            {
                var pitchAlign = bpp == MONO_BITS ? MONO_PITCH : LINEAR_PITCH;
                var pitch = _Align(width, pitchAlign);
                return new Level(pitch, height, slices, (ulong)pitch * height * bpp / BYTE_BITS * slices, NO_ALIGNMENT, tileMode);
            }
            case LINEAR_ALIGNED:
            {
                var pitchAlign = Math.Max(MIN_LINEAR_PITCH, PIPE_INTERLEAVE * BYTE_BITS / bpp);
                var pitch = _Align(width, pitchAlign);
                return new Level(pitch, height, slices, (ulong)pitch * height * bpp / BYTE_BITS * slices, PIPE_INTERLEAVE, LINEAR_ALIGNED);
            }
            case MICRO_THIN or MICRO_THICK:
            {
                var thickness = _Thickness(tileMode);
                var pitchAlign = Math.Max(MICRO_PITCH, PIPE_INTERLEAVE / bpp / thickness);
                if (depth) pitchAlign = _Align(pitchAlign, DEPTH_ALIGNMENT);
                var pitch = _Align(width, pitchAlign);
                var h = _Align(height, MICRO_HEIGHT);
                var s = _Align(slices, thickness);
                return new Level(pitch, h, s, (ulong)pitch * h * bpp / BYTE_BITS * s, PIPE_INTERLEAVE, tileMode);
            }
            default:
            {
                var thickness = _Thickness(tileMode);
                var (mtw, mth) = _MacroTileDims(tileMode);
                var pitchAlign = Math.Max(mtw, mtw * (PIPE_INTERLEAVE / bpp / (MICRO_HEIGHT * thickness)));
                var heightAlign = mth;
                var macroTileBytes = (bpp * mth * mtw * thickness + ROUND_TO_BYTE) / BYTE_BITS;
                var microTileBytes = (thickness * bpp * MICRO_PIXELS + ROUND_TO_BYTE) / BYTE_BITS;
                var baseAlign = Math.Max(macroTileBytes, microTileBytes * PIPES * BANKS);
                var pitch = _Align(width, pitchAlign);
                var h = _Align(height, heightAlign);
                var s = _Align(slices, thickness);
                return new Level(pitch, h, s, (ulong)pitch * h * bpp / BYTE_BITS * s, baseAlign, tileMode);
            }
        }
    }

    public static (uint W, uint H) LevelElements(uint width, uint height, uint level, bool compressed)
    {
        uint w = Math.Max(MIN_EXTENT, ShiftRight(width, (int)level)), h = Math.Max(MIN_EXTENT, ShiftRight(height, (int)level));
        if (level > 0)
        {
            w = BitOperations.RoundUpToPowerOf2(w);
            h = BitOperations.RoundUpToPowerOf2(h);
        }

        if (compressed) { w = (w + BLOCK_PADDING) / BLOCK_EDGE; h = (h + BLOCK_PADDING) / BLOCK_EDGE; }

        return (w, h);
    }

    private static uint _Align(uint v, uint a) => (v + a - 1) / a * a;
}
