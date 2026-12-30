extern alias TitleLibrary;

using TitleLibrary::Boom.Titles;
using TitleLibrary::Boom.Titles.Assets;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class HandheldFontTests
{
    internal static void Headings()
    {
        const string atlas = "/GUI/Fonts/Maps/FontOutline_US_01.tga";
        const int header = 18, side = 256, channels = 4, columns = 13, step = 10;
        const int widthHigh = 13, heightHigh = 15, depth = 16, flags = 17, image = 2;
        const int rgbaDepth = 32, bottom = 8, first = 0, red = 2, alpha = 3;
        const int inkHeight = 19, pairWidth = 4, firstLetter = 9, highByte = 1;
        const string sample = "AB", settings = "GAME SETTINGS", guide = "CONTROL GUIDE";
        const string preview = "Layout Preview", caps = "LAYOUT PREVIEW", blank = " ", unsupported = "ABC!";
        var data = new byte[header + side * side * channels];
        data[image] = image;
        data[widthHigh] = data[heightHigh] = highByte;
        data[depth] = rgbaDepth;
        data[flags] = bottom;
        using var disc = new GameDisc(Stream.Null, [new DiscAsset(atlas, data.Length, stream => stream.Write(data))]);
        Equal(null, HandheldFont.Load(disc));
        Enumerable.Range(first, side).ToList().ForEach(y =>
            Enumerable.Range(first, columns).ToList().ForEach(x =>
            {
                var pixel = header + (y * side + x * step) * channels;
                data[pixel + red] = (byte)(x + 1);
                data[pixel + alpha] = byte.MaxValue;
            }));
        var font = HandheldFont.Load(disc)!;
        var pair = font.Render(sample)!;
        Equal(pairWidth, pair.Width);
        Equal(inkHeight, pair.Height);
        Equal(byte.MaxValue, pair.Rgba[first]);
        Equal((byte)(firstLetter + 1), pair.Rgba[alpha]);
        Equal(byte.MinValue, pair.Rgba[channels + alpha]);
        Equal(inkHeight, font.Render(settings)!.Height);
        Equal(inkHeight, font.Render(guide)!.Height);
        Array.ForEach(Enum.GetValues<TitlePrompt>(), prompt => Equal(inkHeight, font.Render(TitleScene.Caption(prompt))!.Height));
        Equal(font.Render(caps)!.Width, font.Render(preview)!.Width);
        Equal(null, font.Render(blank));
        Equal(null, font.Render(unsupported));

        data[flags] = first;
        Equal(null, HandheldFont.Load(disc));
        using var truncated = new GameDisc(Stream.Null, [new DiscAsset(atlas, data.Length, stream => stream.WriteByte(first))]);
        Equal(null, HandheldFont.Load(truncated));
    }
}
