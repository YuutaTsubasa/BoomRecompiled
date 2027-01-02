extern alias TitleLibrary;

using TitleLibrary::Boom.Titles.Assets;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class AwardPictureTests
{
    private static readonly byte[] DXT5 = "DXT5"u8.ToArray();
    private static readonly byte[] RED_BLUE = [0, 255, 0x3e, 0, 0, 0, 0, 0, 0, 248, 31, 0, 0xe4, 0, 0, 0];
    private static readonly byte[] GREEN = [255, 0, 2, 0, 0, 0, 0, 0, 224, 7];
    private static readonly byte[] EXPECTED = [255, 0, 0, 0, 0, 0, 255, 255, 170, 0, 85, 0, 85, 0, 170, 0, 0, 255, 0, 218];

    internal static void Tiles()
    {
        const int width = 3, height = 2, left = 1, top = 0, stride = 4, count = 24;
        const int next = 16, end = 20;
        var page = new SurfaceMap(width, height, Enumerable.Range(top, count).Select(i => (byte)i).ToArray());
        var tile = AwardCrop.Tile(page, left, top, left, height);
        Equal(true, tile.Rgba.SequenceEqual(page.Rgba[stride..(stride + stride)].Concat(page.Rgba[next..end])));
        Throws<InvalidDataException>(() => AwardCrop.Tile(page, left, top, width, height));
        Throws<InvalidDataException>(() => AwardCrop.Tile(page, top, left, width, height));
        Throws<InvalidDataException>(() => AwardCrop.Disc(tile));
    }

    internal static void Disc()
    {
        const int side = 10, channels = 4, alpha = 3, middle = 55 * channels;
        var page = new SurfaceMap(side, side, Enumerable.Repeat(byte.MaxValue, side * side * channels).ToArray());
        var disc = AwardCrop.Disc(page);
        var muted = Titles.TitleScene.AwardPictures.Muted(disc);
        Equal(byte.MinValue, muted.Rgba[alpha]);
        Equal(byte.MaxValue, muted.Rgba[middle + alpha]);
        Equal(byte.MaxValue, disc.Rgba[middle]);
        Equal(true, muted.Rgba[middle] < disc.Rgba[middle]);
    }

    internal static void Blocks()
    {
        const int header = 128, fourCc = 84, width = 1024, height = 4, start = 0, row = width * height;
        const int pixel = 4, block = 16;
        var data = new byte[header + row];
        Throws<InvalidDataException>(() => LyricAwardArt.DecodeBc3(data, height));
        DXT5.CopyTo(data, fourCc);
        RED_BLUE.CopyTo(data, header);
        GREEN.CopyTo(data, header + block);
        var page = LyricAwardArt.DecodeBc3(data, height);
        Equal(true, page.Rgba[start..(block + pixel)].SequenceEqual(EXPECTED));
    }
}
