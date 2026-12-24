namespace Boom.Ctr.Gpu;

/// <summary>
/// PICA texture and surface formats. Images are stored in 8x8 tiles with Morton order inside a tile; the
/// first row in memory is the top of the image (GL row height-1), so decoders write GL rows bottom-up.
/// </summary>
public static class PicaTexture
{
    private static readonly int[] XLut = [0x00, 0x01, 0x04, 0x05, 0x10, 0x11, 0x14, 0x15];
    private static readonly int[] YLut = [0x00, 0x02, 0x08, 0x0A, 0x20, 0x22, 0x28, 0x2A];

    public static int Morton(int x, int y) => XLut[x & 7] + YLut[y & 7];

    /// <summary>Bits per pixel of a texture format (0-13).</summary>
    public static int Bits(uint format) => format switch
    {
        0 => 32, 1 => 24, 2 or 3 or 4 or 5 or 6 => 16, 7 or 8 or 9 => 8, 0xA or 0xB => 4, 0xC => 4, 0xD => 8, _ => 16,
    };

    public static int Size(uint format, int w, int h) => w * h * Bits(format) / 8;

    /// <summary>Decodes into RGBA8 bytes in GL row order (row 0 = bottom = last row in memory).</summary>
    public static void Decode(ReadOnlySpan<byte> src, uint format, int w, int h, Span<byte> rgba)
    {
        if (format is 0xC or 0xD) { DecodeEtc(src, format == 0xD, w, h, rgba); return; }
        var bits = Bits(format);
        for (var y = 0; y < h; y++)
        {
            var tileRow = (y & ~7) * w;
            var glRow = h - 1 - y;
            for (var x = 0; x < w; x++)
            {
                var texel = tileRow + (x & ~7) * 8 + Morton(x, y); // texel index
                var o = (glRow * w + x) * 4;
                Texel(src, format, texel, bits, rgba.Slice(o, 4));
            }
        }
    }

    private static void Texel(ReadOnlySpan<byte> s, uint format, int texel, int bits, Span<byte> d)
    {
        var a = texel * bits / 8;
        if (a + Math.Max(1, bits / 8) > s.Length) { d.Clear(); return; }
        switch (format)
        {
            case 0: d[0] = s[a + 3]; d[1] = s[a + 2]; d[2] = s[a + 1]; d[3] = s[a]; break;
            case 1: d[0] = s[a + 2]; d[1] = s[a + 1]; d[2] = s[a]; d[3] = 255; break;
            case 2: { var p = s[a] | s[a + 1] << 8; d[0] = E5(p >> 11); d[1] = E5((p >> 6) & 31); d[2] = E5((p >> 1) & 31); d[3] = (byte)((p & 1) * 255); break; }
            case 3: { var p = s[a] | s[a + 1] << 8; d[0] = E5(p >> 11); d[1] = E6((p >> 5) & 63); d[2] = E5(p & 31); d[3] = 255; break; }
            case 4: { var p = s[a] | s[a + 1] << 8; d[0] = E4(p >> 12); d[1] = E4((p >> 8) & 15); d[2] = E4((p >> 4) & 15); d[3] = E4(p & 15); break; }
            case 5: d[0] = d[1] = d[2] = s[a + 1]; d[3] = s[a]; break;
            case 6: d[0] = s[a + 1]; d[1] = s[a]; d[2] = 0; d[3] = 255; break;
            case 7: d[0] = d[1] = d[2] = s[a]; d[3] = 255; break;
            case 8: d[0] = d[1] = d[2] = 0; d[3] = s[a]; break;
            case 9: d[0] = d[1] = d[2] = E4(s[a] >> 4); d[3] = E4(s[a] & 15); break;
            case 0xA: { var n = (texel & 1) != 0 ? s[a] >> 4 : s[a] & 15; d[0] = d[1] = d[2] = E4(n); d[3] = 255; break; }
            case 0xB: { var n = (texel & 1) != 0 ? s[a] >> 4 : s[a] & 15; d[0] = d[1] = d[2] = 0; d[3] = E4(n); break; }
            default: d.Clear(); break;
        }
    }

    private static byte E4(int v) => (byte)(v * 17);
    private static byte E5(int v) => (byte)((v << 3) | (v >> 2));
    private static byte E6(int v) => (byte)((v << 2) | (v >> 4));

    private static readonly int[,] EtcModifiers =
    {
        { 2, 8 }, { 5, 17 }, { 9, 29 }, { 13, 42 }, { 18, 60 }, { 24, 80 }, { 33, 106 }, { 47, 183 },
    };

    private static void DecodeEtc(ReadOnlySpan<byte> src, bool alpha, int w, int h, Span<byte> rgba)
    {
        var blockSize = alpha ? 16 : 8;
        var tile = 0;
        for (var ty = 0; ty < h; ty += 8)
        for (var tx = 0; tx < w; tx += 8, tile++)
        for (var sub = 0; sub < 4; sub++)
        {
            var o = (tile * 4 + sub) * blockSize;
            if (o + blockSize > src.Length) return;
            var alphas = alpha ? BitConverter.ToUInt64(src.Slice(o, 8)) : ulong.MaxValue;
            var block = BitConverter.ToUInt64(src.Slice(o + (alpha ? 8 : 0), 8));
            var bx = tx + (sub & 1) * 4;
            var by = ty + (sub >> 1) * 4;
            for (var x = 0; x < 4; x++)
            for (var y = 0; y < 4; y++)
            {
                int px = bx + x, py = by + y;
                if (px >= w || py >= h) continue;
                var c = EtcTexel(block, x, y);
                var d = ((h - 1 - py) * w + px) * 4;
                rgba[d] = c.R; rgba[d + 1] = c.G; rgba[d + 2] = c.B;
                rgba[d + 3] = alpha ? E4((int)((alphas >> (4 * (x * 4 + y))) & 0xF)) : (byte)255;
            }
        }
    }

    private static (byte R, byte G, byte B) EtcTexel(ulong block, int x, int y)
    {
        var flip = ((block >> 32) & 1) != 0;
        var diff = ((block >> 33) & 1) != 0;
        var second = flip ? y >= 2 : x >= 2;
        var table = (int)((block >> (second ? 34 : 37)) & 7);
        int r, g, b;
        if (diff)
        {
            int r1 = (int)((block >> 59) & 31), g1 = (int)((block >> 51) & 31), b1 = (int)((block >> 43) & 31);
            if (second)
            {
                r1 += Sign3((int)((block >> 56) & 7));
                g1 += Sign3((int)((block >> 48) & 7));
                b1 += Sign3((int)((block >> 40) & 7));
            }
            r = E5(r1 & 31); g = E5(g1 & 31); b = E5(b1 & 31);
        }
        else
        {
            r = E4((int)((block >> (second ? 56 : 60)) & 15));
            g = E4((int)((block >> (second ? 48 : 52)) & 15));
            b = E4((int)((block >> (second ? 40 : 44)) & 15));
        }
        var i = x * 4 + y;
        var msb = (int)((block >> (16 + i)) & 1);
        var lsb = (int)((block >> i) & 1);
        var m = EtcModifiers[table, lsb];
        if (msb != 0) m = -m;
        return (Clamp(r + m), Clamp(g + m), Clamp(b + m));
    }

    private static int Sign3(int v) => v >= 4 ? v - 8 : v;
    private static byte Clamp(int v) => (byte)Math.Clamp(v, 0, 255);

}
