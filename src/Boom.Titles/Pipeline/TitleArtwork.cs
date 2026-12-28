using Boom.Formats.Wiiu;
using System.Buffers.Binary;

namespace Boom.Titles.Assets;

internal static class TitleArtwork
{
    private readonly struct BottomUpBgr(byte[] data, byte[] pixels, int header, int width, int height) : IPixelVisitor
    {
        public void Visit(int index)
        {
            const int channels = 3, rgba = 4, red = 2;
            int source = header + ((height - index / width - 1) * width + index % width) * channels;
            int target = index * rgba;
            pixels[target++] = data[source + red];
            pixels[target++] = data[source + 1];
            pixels[target++] = data[source];
            pixels[target] = byte.MaxValue;
        }
    }

    private const string ATLAS_PREFIX = "libs/ui/gfx/start_views_";
    private const string EXTENSION = ".dds";
    private const string MAIN_PAGE = "i1";
    private const string SECOND_PAGE = "i5";

    private static readonly byte[] TGA = "\0\0\u0002"u8.ToArray();
    internal static SurfaceMap BootImage(DiscAsset asset, bool gamePad = false)
    {
        const int tvWidth = 1280, tvHeight = 720, padWidth = 854, padHeight = 480;
        const int header = 18, footer = 26, channels = 3, rgba = 4;
        var width = gamePad ? padWidth : tvWidth;
        var height = gamePad ? padHeight : tvHeight;
        var size = header + width * height * channels;
        const int widthOffset = 12, heightOffset = 14, depthOffset = 16, bits = 24;
        const string invalid = "Unexpected Wii U boot image.";
        if (asset.Bytes != size + footer) throw new InvalidDataException(invalid);

        var data = new byte[size + footer];
        using var stream = new MemoryStream(data);
        asset.Copy(stream);
        if (stream.Position != data.Length || !data.AsSpan().StartsWith(TGA) ||
            BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(widthOffset)) != width ||
            BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(heightOffset)) != height ||
            BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(depthOffset)) != bits)
            throw new InvalidDataException(invalid);

        var pixels = new byte[width * height * rgba];
        const int first = 0;
        var visitor = new BottomUpBgr(data, pixels, header, width, height);
        PixelTraversal.Apply(ref visitor, first, width * height);
        return new(width, height, pixels);
    }

    public static (SurfaceMap Logo, SurfaceMap Start) Lyric(GameDisc disc)
    {
        const string SOURCE = "/content/Sonic_Crytek/frontend.wiiu.stream";
        var archive = new Lazy<CryEntry[]>(() => CryStream.DefaultAssets(disc.Find(SOURCE)).ToArray());
        SurfaceMap Atlas(string page)
        {
            var selector = ATLAS_PREFIX + page + EXTENSION;
            return DdsAtlas.Decode(archive.Value.Single(e => e.Name == selector).Decode());
        }

        return (Atlas(MAIN_PAGE), Atlas(SECOND_PAGE));
    }
}
