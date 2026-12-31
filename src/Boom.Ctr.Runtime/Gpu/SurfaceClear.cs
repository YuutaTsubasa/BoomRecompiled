using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;
using static BitHelper;

namespace Boom.Ctr.Gpu;

internal static class SurfaceClear
{
    private const int UNSUPPORTED = 0, TILE_SIDE = 8, FIRST = 0, WORD_BYTES = sizeof(uint), HALF_BYTES = sizeof(ushort), RGB_BYTES = 3;
    private const int RGBA8 = 0, DEPTH_16 = 0, DEPTH_24 = 2, DEPTH_STENCIL = 3, STENCIL_BITS = 8;
    private const uint FAR_DEPTH = 0xffffff00u, NEAR_DEPTH = 0u;

    internal static bool TryGet(uint address, int width, int height, uint format, bool depth, out uint value)
    {
        value = NEAR_DEPTH;
        if (M.CHECKED || !BitConverter.IsLittleEndian || width <= 0 || height <= 0 ||
            width % TILE_SIDE != 0 || height % TILE_SIDE != 0) return false;

        var stride = (depth, format) switch
        {
            (false, RGBA8) or (true, DEPTH_STENCIL) => WORD_BYTES,
            (true, DEPTH_16) => HALF_BYTES,
            (true, DEPTH_24) => RGB_BYTES,
            _ => UNSUPPORTED,
        };
        if (stride == UNSUPPORTED) return false;

        var region = M.Region(address);
        var pixels = (long)width * height;
        if (pixels > int.MaxValue / stride || address + pixels * stride > (long)region.Start + region.Size) return false;

        var bytes = M.Span(address, (int)pixels * stride);
        if (stride != WORD_BYTES) return _DepthOnly(bytes, out value);

        var words = MemoryMarshal.Cast<byte, uint>(bytes);
        var first = words[FIRST];
        if (words.ContainsAnyExcept(first)) return false;

        value = depth ? BitOperations.RotateLeft(first, STENCIL_BITS) : BinaryPrimitives.ReverseEndianness(first);
        return !depth || Mask(value, FAR_DEPTH) is NEAR_DEPTH or FAR_DEPTH;
    }

    private static bool _DepthOnly(ReadOnlySpan<byte> bytes, out uint value)
    {
        var first = bytes[FIRST];
        value = first == byte.MaxValue ? FAR_DEPTH : NEAR_DEPTH;
        return first is byte.MinValue or byte.MaxValue && !bytes.ContainsAnyExcept(first);
    }
}
