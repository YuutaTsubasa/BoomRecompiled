using System.Buffers.Binary;
using Boom.Ctr.Gpu;
using Boom.Formats.Ctr;

namespace Boom.Titles.Assets;

internal static class GameIcon
{
    private readonly struct TgaPixel(byte[] source, byte[] rgba, bool topDown) : IPixelVisitor
    {
        public void Visit(int index)
        {
            int row = index / TV_SIZE;
            int line = topDown ? row : TV_SIZE - 1 - row;
            int src = HEADER + (line * TV_SIZE + index % TV_SIZE) * PIXEL, dst = index * PIXEL;
            rgba[dst] = source[src + RED];
            rgba[dst + GREEN] = source[src + GREEN];
            rgba[dst + RED] = source[src];
            rgba[dst + ALPHA] = source[src + ALPHA];
        }
    }

    private const string ICON = "icon", TV_ICON = "/meta/iconTex.tga";
    private const int START = 0, PIXEL = 4, CARD_SIZE = 48, TV_SIZE = 128;
    private const int LARGE = 0x24c0, SMDH_SIZE = 0x36c0, RGB565 = 3, ROW = CARD_SIZE * PIXEL;
    private const int HEADER = 18, FOOTER = 26, WIDTH = 12, HEIGHT = 14, DEPTH = 16, FLAGS = 17;
    private const int TV_BYTES = TV_SIZE * TV_SIZE * PIXEL, BITS = 32, GREEN = 1, RED = 2, ALPHA = 3;
    private const byte BOTTOM = 8, TOP = 40;
    private static readonly byte[] TGA = "\0\0\u0002"u8.ToArray();
    private static readonly byte[] MAGIC = "SMDH"u8.ToArray();

    internal static SurfaceMap? Read(Ncsd? card, DiscAsset[] assets)
    {
        try
        {
            if (card != null)
            {
                var exe = card.OpenPartition(START).OpenExeFs();
                return exe.Files.TryGetValue(ICON, out var icon) && icon.Size == SMDH_SIZE ? Card(exe.Read(ICON)) : null;
            }

            var asset = Array.Find(assets, a => a.Path.Equals(TV_ICON, StringComparison.OrdinalIgnoreCase));
            if (asset == null || asset.Bytes is not (HEADER + TV_BYTES or HEADER + TV_BYTES + FOOTER)) return null;

            var bytes = new byte[asset.Bytes];
            using var data = new MemoryStream(bytes);
            asset.Copy(data);
            return data.Position == bytes.Length ? Television(bytes) : null;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or OverflowException)
        {
            return null;
        }
    }

    internal static SurfaceMap? Card(byte[] data)
    {
        if (data.Length != SMDH_SIZE || !data.AsSpan().StartsWith(MAGIC)) return null;

        var pixels = new byte[CARD_SIZE * ROW];
        PicaTexture.Decode(data.AsSpan(LARGE), RGB565, CARD_SIZE, CARD_SIZE, pixels);
        var upright = new byte[pixels.Length];
        Enumerable.Range(START, CARD_SIZE).ToList().ForEach(y =>
            pixels.AsSpan((CARD_SIZE - 1 - y) * ROW, ROW).CopyTo(upright.AsSpan(y * ROW)));
        return new(CARD_SIZE, CARD_SIZE, upright);
    }

    internal static SurfaceMap? Television(byte[] data)
    {
        if (data.Length < HEADER + TV_BYTES || !data.AsSpan().StartsWith(TGA) ||
            BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(WIDTH)) != TV_SIZE ||
            BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(HEIGHT)) != TV_SIZE ||
            data[DEPTH] != BITS || data[FLAGS] is not (TOP or BOTTOM)) return null;

        var pixels = new byte[TV_BYTES];
        var visitor = new TgaPixel(data, pixels, data[FLAGS] == TOP);
        PixelTraversal.Apply(ref visitor, START, TV_SIZE * TV_SIZE);
        return new(TV_SIZE, TV_SIZE, pixels);
    }
}
