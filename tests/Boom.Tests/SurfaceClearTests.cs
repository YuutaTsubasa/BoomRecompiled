using System.Runtime.InteropServices;
using Boom.Ctr;
using Boom.Ctr.Gpu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class SurfaceClearTests
{
    private const uint ADDRESS = 0x47500000, PAGE = 0x1000, RGBA = 0, RGB = 1, D16 = 0, D24 = 2, D24S8 = 3;
    private const int WIDTH = 16, HEIGHT = 8, EMPTY_HEIGHT = 0, WORD_BYTES = sizeof(uint), BYTE_COUNT = WIDTH * HEIGHT * WORD_BYTES;
    private const uint COLOR = 0x82743a12, RGBA_WORD = 0x123a7482, NEAR = 0x9d000000, FAR = 0x28ffffff;
    private const uint NEAR_PACKED = 0x0000009d, FAR_PACKED = 0xffffff28, INTERMEDIATE = 0x247beedf;
    private const uint NO_STENCIL = 0xffffff00, EMPTY_PIXEL = 0;

    internal static void PackedSurfaces()
    {
        M.Initialize();
        M.Map(ADDRESS, PAGE);
        var words = MemoryMarshal.Cast<byte, uint>(M.Span(ADDRESS, BYTE_COUNT));
        words.Fill(COLOR);
        _Check(RGBA, false, RGBA_WORD);
        words[^1] = EMPTY_PIXEL;
        Equal(false, SurfaceClear.TryGet(ADDRESS, WIDTH, HEIGHT, RGBA, false, out _));
        words.Fill(NEAR);
        _Check(D24S8, true, NEAR_PACKED);
        words.Fill(FAR);
        _Check(D24S8, true, FAR_PACKED);
        words.Fill(INTERMEDIATE);
        Equal(false, SurfaceClear.TryGet(ADDRESS, WIDTH, HEIGHT, D24S8, true, out _));

        words.Fill(uint.MaxValue);
        _Check(D16, true, NO_STENCIL);
        _Check(D24, true, NO_STENCIL);
        words.Clear();
        _Check(D16, true, EMPTY_PIXEL);
        _Check(D24, true, EMPTY_PIXEL);
        Equal(false, SurfaceClear.TryGet(ADDRESS, WIDTH, HEIGHT, RGB, false, out _));
        Equal(false, SurfaceClear.TryGet(ADDRESS, WIDTH - 1, HEIGHT, RGBA, false, out _));
        Equal(false, SurfaceClear.TryGet(ADDRESS + PAGE - WORD_BYTES, WIDTH, HEIGHT, RGBA, false, out _));
        Equal(false, SurfaceClear.TryGet(ADDRESS, WIDTH, EMPTY_HEIGHT, RGBA, false, out _));
    }

    private static void _Check(uint format, bool depth, uint expected)
    {
        var enabled = BitConverter.IsLittleEndian && !M.CHECKED;
        Equal(enabled, SurfaceClear.TryGet(ADDRESS, WIDTH, HEIGHT, format, depth, out var word));
        if (!enabled) return;

        Equal(expected, word);
    }
}
