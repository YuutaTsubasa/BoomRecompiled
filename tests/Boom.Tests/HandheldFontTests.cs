extern alias TitleLibrary;

using TitleLibrary::Boom.Titles;
using TitleLibrary::Boom.Titles.Assets;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class HandheldFontTests
{
    private static readonly (int Top, int Count)[] ATLAS_ROWS =
    [
        (5, 17), (31, 14), (56, 13), (81, 13), (106, 13), (131, 13), (155, 16), (180, 15), (206, 15),
    ];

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
        Equal(null, HandheldFont.Load(disc, headings: true));
        _Achievements(disc, data);

        data[flags] = first;
        Equal(null, HandheldFont.Load(disc));
        using var truncated = new GameDisc(Stream.Null, [new DiscAsset(atlas, data.Length, stream => stream.WriteByte(first))]);
        Equal(null, HandheldFont.Load(truncated));
    }

    private static void _Achievements(GameDisc disc, byte[] data)
    {
        const int header = 18, side = 256, channels = 4, step = 10, first = 0, red = 2, alpha = 3;
        const int height = 24, advance = 3, limit = 64, quoteWidth = step + 1;
        const byte capitalA = 10, lowercaseA = 4, hash = 9, digitZero = 13, firstStroke = 8, secondStroke = 9;
        const string sample = "Aa#0", quote = "\"", punctuation = "?!'-,...:;/", unsupported = "★";
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
        data.AsSpan(header).Clear();
        Array.ForEach(ATLAS_ROWS, row => Enumerable.Range(first, row.Count).ToList().ForEach(x =>
        {
            var pixel = header + ((side - 1 - row.Top) * side + x * step) * channels;
            data[pixel + red] = (byte)(x + 1);
            data[pixel + alpha] = byte.MaxValue;
        }));
        var font = HandheldFont.Load(disc, headings: true)!;
        var line = font.Render(sample)!;
        Equal(height, line.Height);
        byte[] expected = [capitalA, lowercaseA, hash, digitZero];
        Enumerable.Range(first, expected.Length).ToList().ForEach(i =>
            Equal(expected[i], line.Rgba[advance * channels * i + alpha]));
        var mark = font.Render(quote)!;
        Equal(quoteWidth, mark.Width);
        Equal(firstStroke, mark.Rgba[alpha]);
        Equal(secondStroke, mark.Rgba[step * channels + alpha]);
        Equal(height, font.Render(alphabet)!.Height);
        Equal(height, font.Render(punctuation)!.Height);
        Equal(height, font.Render(new string(sample[first], limit))!.Height);
        Equal(null, font.Render(new string(sample[first], limit + 1)));
        Equal(null, font.Render(unsupported));
    }
}
