using System.Buffers.Binary;

namespace Boom.Titles.Assets;

internal static class TitleArtwork
{
    private const string ATLAS_PREFIX = "libs/ui/gfx/start_views_";
    private const string EXTENSION = ".dds";
    private const string MAIN_PAGE = "i1";
    private const string SECOND_PAGE = "i5";

    // The US disc carries a bottom-up, uncompressed 24-bit TV image. Reading this
    // small, fixed-format file does not require the recompiled movie decoder.
    internal static SurfaceMap BootImage(DiscAsset asset)
    {
        const int width = 1280, height = 720, header = 18, footer = 26, channels = 3, rgba = 4;
        const int size = header + width * height * channels;
        const int widthOffset = 12, heightOffset = 14, depthOffset = 16, bits = 24;
        const string invalid = "Unexpected Wii U boot image.";
        if (asset.Bytes != size + footer) throw new InvalidDataException(invalid);

        var data = new byte[size + footer];
        using var stream = new MemoryStream(data);
        asset.Copy(stream);
        if (stream.Position != data.Length || !data.AsSpan().StartsWith("\0\0\u0002"u8) ||
            BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(widthOffset)) != width ||
            BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(heightOffset)) != height ||
            BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(depthOffset)) != bits)
            throw new InvalidDataException(invalid);

        var pixels = new byte[width * height * rgba];
        for (int y = 0; y < height; y++)
        {
            int source = header + (height - y - 1) * width * channels;
            int target = y * width * rgba;
            for (int x = 0; x < width; x++)
            {
                pixels[target++] = data[source + 2];
                pixels[target++] = data[source + 1];
                pixels[target++] = data[source];
                pixels[target++] = byte.MaxValue;
                source += channels;
            }
        }
        return new(width, height, pixels);
    }

    public static (SurfaceMap Logo, SurfaceMap Start) Lyric(GameDisc disc)
    {
        const string SOURCE = "/content/Sonic_Crytek/frontend.wiiu.stream";
        var archive = new Lazy<CryEntry[]>(() => CryStream.DefaultAssets(disc.Assets.Single(a => a.Path == SOURCE)).ToArray());
        SurfaceMap Atlas(string page)
        {
            var selector = ATLAS_PREFIX + page + EXTENSION;
            return DdsAtlas.Decode(archive.Value.Single(e => e.Name == selector).Decode());
        }

        return (Atlas(MAIN_PAGE), Atlas(SECOND_PAGE));
    }
}
