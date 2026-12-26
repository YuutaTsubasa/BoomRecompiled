extern alias TitleLibrary;

using System.Buffers.Binary;
using TitleLibrary::Boom.Titles.Assets;
using TitleLibrary::Boom.Titles.Display;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class SecondaryPreviewTests
{
    internal static void Preview()
    {
        const int width = 854, height = 480, header = 18, footer = 26, bgr = 3;
        const int type = 2, widthOffset = 12, heightOffset = 14, depthOffset = 16;
        const byte uncompressed = 2, bits = 24, red = 50, green = 30, blue = 10;
        const string path = "/meta/bootDrcTex.tga";
        var bytes = new byte[header + width * height * bgr + footer];
        bytes[type] = uncompressed;
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(widthOffset), width);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(heightOffset), height);
        bytes[depthOffset] = bits;
        byte[] pixel = [blue, green, red];
        pixel.CopyTo(bytes, header + (height - 1) * width * bgr);
        using var disc = new GameDisc(Stream.Null, [new(path, bytes.Length, output => output.Write(bytes))]);
        var pad = SecondaryPreview.Read(disc, true)!;
        Equal(width, pad.Width);
        Equal(height, pad.Height);
        Equal(true, pad.Rgba.AsSpan().StartsWith(new byte[] { red, green, blue, byte.MaxValue }));
        Equal(null, SecondaryPreview.Read(disc, false));
        bytes[depthOffset] = byte.MinValue;
        Equal(null, SecondaryPreview.Read(disc, true));
        using var empty = new GameDisc(Stream.Null, []);
        Equal(null, SecondaryPreview.Read(empty, true));
        _Touch(false);
        _Touch(true);
    }

    private static void _Touch(bool fire)
    {
        const int tiny = 1, size = 400, rgba = 4, half = 2, horizontal = 4, vertical = 3;
        var art = new SurfaceMap(size, size, new byte[size * size * rgba]);
        art.Rgba[(size / half * size + size / half) * rgba] = byte.MaxValue;
        var frame = HandheldTitleScene.CropTouchArt(art, fire)!;
        Equal(frame.Width * vertical, frame.Height * horizontal);
        Equal(byte.MaxValue, frame.Rgba[(frame.Height / half * frame.Width + frame.Width / half) * rgba]);
        Equal(null, HandheldTitleScene.CropTouchArt(new(tiny, tiny, new byte[rgba]), fire));
    }
}
