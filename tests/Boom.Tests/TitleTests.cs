extern alias TitleLibrary;

global using Titles = TitleLibrary::Boom.Titles;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.Json;
using Boom.Formats.Wiiu;
using Boom.Launcher;
using TitleLibrary::Boom.Titles;
using TitleLibrary::Boom.Titles.Assets;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class TitleTests
{
    private static readonly byte[] ICON_HEADER = "SMDH"u8.ToArray();

    internal static void GameIcons()
    {
        const int smdhSize = 0x36c0, iconStart = 0x24c0, redHigh = 0xf8, side = 48;
        const int header = 18, width = 12, height = 14, depth = 16, flags = 17, image = 2;
        const int tvSize = 128, bytes = 4, rgbDepth = 32, bottom = 8, top = 40;
        const int first = 0, red = 2, alpha = 3, green = 1;
        var card = new byte[smdhSize];
        Equal(null, GameIcon.Card(card));
        ICON_HEADER.CopyTo(card, first);
        card[iconStart + 1] = redHigh;
        var tile = GameIcon.Card(card)!;
        Equal(side, tile.Width);
        Equal(byte.MaxValue, tile.Rgba[first]);
        Equal(byte.MinValue, tile.Rgba[green]);
        Equal(null, GameIcon.Card(card[..^1]));

        var tv = new byte[header + tvSize * tvSize * bytes];
        tv[image] = image;
        tv[width] = tv[height] = tvSize;
        tv[depth] = rgbDepth;
        tv[flags] = bottom;
        tv[header + red] = tv[header + alpha] = byte.MaxValue;
        Equal(null, GameIcon.Television(tv[..^1]));
        Equal(byte.MaxValue, GameIcon.Television(tv)!.Rgba[(tvSize - 1) * tvSize * bytes]);
        tv[flags] = top;
        var icon = GameIcon.Television(tv)!;
        Equal(byte.MaxValue, icon.Rgba[first]);
        Equal(byte.MaxValue, icon.Rgba[alpha]);
        Equal(byte.MinValue, icon.Rgba[red]);
    }

    internal static void PickerResizing()
    {
        const int width = ScreenLayout.CANVAS_WIDTH, height = ScreenLayout.CANVAS_HEIGHT;
        const int hd = 1920, fullHeight = 1080, clientWidth = 1915, clientHeight = 1022, expanded = 1349;
        const int ultrawide = 2560, fourThirds = 960;
        const float tabX = 398, tabY = 679, margin = 34, center = 640, midline = 360, half = .5f;
        const float rowX = 450, rowY = 320, inset = 120, extra = 240, gap = 810;
        var standard = PickerLayout.FromOutput(hd, fullHeight);
        Equal(new PickerLayout(width, height), standard);
        Equal((tabX, tabY), standard.Pointer(tabX, tabY, true));

        var maximized = PickerLayout.FromOutput(clientWidth, clientHeight);
        Equal(new PickerLayout(expanded, height), maximized);
        Equal((float)expanded, maximized.PanelEdge(width));
        Equal((tabX, tabY), maximized.Pointer(tabX + margin, tabY, true));

        var wide = PickerLayout.FromOutput(ultrawide, fullHeight);
        Equal((center, midline), wide.Pointer(wide.Width * half, midline, true));
        Equal((rowX, rowY), wide.Pointer(rowX + wide.Left, rowY, false));

        var tall = PickerLayout.FromOutput(fourThirds, height);
        Equal(new PickerLayout(width, fourThirds), tall);
        Equal((rowX, rowY), tall.Pointer(rowX, rowY + inset, false));
        Equal((tabX, tabY), tall.Pointer(tabX, tabY + extra, true));
        Equal(true, tall.Pointer(tabX, gap, true).Y < PickerLayout.FOOTER);
        Equal(true, tall.Pointer(tabX, gap, false).Y >= height);
    }

    internal static void StandaloneTitles()
    {
        RuntimeHelpers.RunClassConstructor(typeof(TitleScene).TypeHandle);
        const string missing = "unbound.cci";
        var files = new GameFiles(missing);
        using var scene = new TitleScene(files);
        Equal(files, scene.Files);
        Equal(false, scene.Ready);
        Equal(null, scene.Error);
    }

    internal static void BootArtwork()
    {
        const int width = 1280, height = 720, header = 18, footer = 26, bgr = 3;
        var bytes = new byte[header + width * height * bgr + footer];
        const int type = 2, uncompressed = 2, compressed = 10, widthOffset = 12, heightOffset = 14, depthOffset = 16, bits = 24;
        const byte red = 30, green = 20, blue = 10;
        const string assetName = "boot";
        bytes[type] = uncompressed;
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(widthOffset), width);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(heightOffset), height);
        bytes[depthOffset] = bits;
        byte[] color = [blue, green, red];
        color.CopyTo(bytes, header + (height - 1) * width * bgr);
        var asset = new DiscAsset(assetName, bytes.Length, output => output.Write(bytes));
        var frame = TitleArtwork.BootImage(asset);
        Equal(width, frame.Width);
        Equal(height, frame.Height);
        Equal(true, frame.Rgba.AsSpan().StartsWith(new byte[] { red, green, blue, byte.MaxValue }));
        bytes[type] = compressed;
        var rejected = false;
        try { TitleArtwork.BootImage(asset); }
        catch (InvalidDataException) { rejected = true; }

        Equal(true, rejected);
    }

    internal static void LocalGameImport()
    {
        const string host = "Boom Recompiled.exe", script = "build-game.ps1", scripts = "scripts";
        const string guide = "START-HERE.txt", image = "US [one] & two.wux", disc = "disc key", common = "common key";
        const string prepare = "--prepare-local";
        var job = Guid.NewGuid();
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var builder = Path.Combine(root.CreateSubdirectory(scripts).FullName, script);
            File.WriteAllText(builder, string.Empty);
            Equal(false, LocalBuild.Package(root.FullName));
            File.WriteAllText(Path.Combine(root.FullName, guide), string.Empty);
            Equal(true, LocalBuild.Package(root.FullName));
            var library = new Library(root.FullName);
            var files = new GameFiles(image, disc, common);
            const string dotnet = "dotnet";
            var managed = LocalBuild.Command(root.FullName, dotnet, Game.All.First(game => !game.WiiU), files, job);
            Equal(typeof(LocalBuild).Assembly.Location, managed.ArgumentList.First());
            Array.ForEach(Game.All, game =>
            {
                Equal(false, library.HasBuild(game));
                var info = LocalBuild.Command(root.FullName, host, game, files, job);
                Equal(host, info.FileName);
                Equal(true, info.RedirectStandardOutput);
                Equal(true, info.RedirectStandardError);
                Equal(false, info.UseShellExecute);
                Equal(true, info.CreateNoWindow);
                Equal(root.FullName, info.WorkingDirectory);
                string[] args = [prepare, game.Id, job.ToString(), files.Image];
                if (game.WiiU) args = [..args, files.DiscKey!, files.CommonKey!];
                Equal(true, args.SequenceEqual(info.ArgumentList));
            });
        }
        finally { root.Delete(true); }
    }

    internal static void DesktopCardPreparation()
    {
        const string fire = "fi", fireCache = "portable-v2", crystalCache = "portable-v1";
        const string entry = "Program.cs", body = "return 0;", image = "card.3ds", bin = "bin";
        const string code = "code.bin", header = "exheader.bin", run = "--run-local";
        const int original = 0, alternate = 1;
        var root = Directory.CreateTempSubdirectory();
        try
        {
            const string folder = "source", table = "Table.cs";
            var library = new Library(root.FullName);
            var source = root.CreateSubdirectory(folder);
            File.WriteAllText(Path.Combine(source.FullName, entry), body);
            File.WriteAllText(Path.Combine(source.FullName, table), string.Empty);
            Equal(false, LocalBuild.CanPrepare(Game.All.Single(game => game.WiiU)));
            Array.ForEach(Game.All.Where(game => !game.WiiU).ToArray(), game =>
            {
                Equal(true, LocalBuild.CanPrepare(game));
                var cache = library.PreparedDirectory(game, original);
                Equal(game.Id == fire ? fireCache : crystalCache, Path.GetFileName(cache));
                Equal(false, cache == library.BuildDirectory(game));
                Equal(Path.GetDirectoryName(cache), Path.GetDirectoryName(library.Scratch(game, Guid.NewGuid())));
                Compiler.GameCompiler.Compile(source.FullName, Path.Combine(cache, bin), game.Assembly);
                File.WriteAllBytes(Path.Combine(cache, code), []);
                Equal(false, library.HasBuild(game));
                File.WriteAllBytes(Path.Combine(cache, header), []);
                Equal(true, library.HasBuild(game));
                Equal(false, library.HasBuild(game, alternate));
                if (Library.RequiresVulkan) return;

                var start = library.Start(game, new GameFiles(image));
                Equal(LocalBuild.Host, start.FileName);
                string[] prefix = [run, game.Id, cache];
                Equal(true, start.ArgumentList.SkipWhile(value => value != run).Take(prefix.Length).SequenceEqual(prefix));
            });
        }
        finally { root.Delete(true); }
    }

    internal static void PortableCompiler()
    {
        const string entry = "Program.cs", table = "Table.cs", functions = "Functions_000.cs";
        const string name = "Sample", part = "Boom.Part000", extension = ".dll", project = ".csproj", bin = "bin";
        const string call = "return SampleFunctions.Value();";
        const string body = "public static class SampleFunctions { public static int Value() => 42; }";
        const string items = """<Project><ItemGroup><Compile Include="../Functions_000.cs"/></ItemGroup></Project>""";
        var root = Directory.CreateTempSubdirectory();
        try
        {
            void Write(string file, string content) => File.WriteAllText(Path.Combine(root.FullName, file), content);
            Write(entry, call);
            Write(table, string.Empty);
            Write(functions, body);
            var output = Path.Combine(root.FullName, bin);
            Compiler.GameCompiler.Compile(root.FullName, output, name);
            var main = Path.Combine(output, name + extension);
            Equal(true, Library.PortableAssembly(main, name));
            Equal(false, Library.PortableAssembly(main, part));
            File.Delete(main);
            root.CreateSubdirectory(part);
            Write(Path.Combine(part, part + project), items);
            const int empty = 0, single = 1;
            var progress = (empty, empty);
            Compiler.GameCompiler.Compile(root.FullName, output, name, (index, count) => progress = (index, count));
            Equal((single, single), progress);
            Equal(true, Library.PortableAssembly(main, name));
            File.Delete(Path.Combine(output, part + extension));
            Equal(false, Library.PortableAssembly(main, name));
        }
        finally { root.Delete(true); }
    }

    private const int LYRIC_WIDTH = 1280, LYRIC_HEIGHT = 720, LYRIC_FPS = 30, INTEGER_RATE_DENOMINATOR = 1;
    private const int SAMPLE_RATE = 32000, STEREO = 2, STREAM_START = 0;

    private static readonly byte[] CACHE_MAGIC = "ROLTITLE1"u8.ToArray();
    private static readonly byte[] CACHE_SOURCE = "source"u8.ToArray(), CACHE_DATA = "payload"u8.ToArray();

    internal static void LegacyTitleCache()
    {
        const string suffix = ".title", symbol = "fixture";
        const uint start = 12, sda = 15, sda2 = 25, address = 42;
        var metadata = JsonSerializer.SerializeToUtf8Bytes(new
        {
            DataStart = start, Sda = sda, Sda2 = sda2,
            Imports = Array.Empty<RpxImport>(), Symbols = new Dictionary<string, uint> { [symbol] = address }
        });
        using var cache = new MemoryStream();
        using var writer = new BinaryWriter(cache);
        writer.Write(CACHE_MAGIC);
        writer.Write(SHA256.HashData(CACHE_SOURCE));
        writer.Write(metadata.Length);
        writer.Write(metadata);
        writer.Write(CACHE_DATA);
        writer.Write(SHA256.HashData(cache.ToArray()));

        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, CACHE_SOURCE);
            File.WriteAllBytes(path + suffix, cache.ToArray());
            var (info, data) = TitleImage.Load(path);
            Equal(start, info.DataStart);
            Equal(sda, info.Sda);
            Equal(sda2, info.Sda2);
            Equal(address, info.Symbols[symbol]);
            Equal(true, data.Span.SequenceEqual(CACHE_DATA));
            Equal(true, metadata.SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(info)));
        }
        finally
        {
            File.Delete(path + suffix);
            File.Delete(path);
        }
    }

    internal static void LyricPlayback()
    {
        const short left = -123, right = 456, silent = 0;
        const int loopStart = 1, loopEnd = 3, rateNumerator = 30000, rateDenominator = 1001;
        const byte videoWithAudio = 42, videoOnly = 17;
        using var stream = new MemoryStream();
        short[] samples = [left, right, silent, silent, short.MinValue, short.MaxValue];
        var clip = new PcmClip(SAMPLE_RATE, STEREO, samples, loopStart, loopEnd);
        var first = new byte[LyricStream.FrameBytes(LYRIC_WIDTH, LYRIC_HEIGHT)];
        Array.Fill(first, videoOnly);
        LyricStream.WriteHeader(stream, LYRIC_WIDTH, LYRIC_HEIGHT, rateNumerator, rateDenominator, first);
        stream.Position = STREAM_START;
        var header = LyricStream.ReadHeader(stream);
        Equal(stream.Length, stream.Position);
        Equal(true, first.SequenceEqual(header.First));
        Equal(LYRIC_WIDTH, header.Width);
        Equal(LYRIC_HEIGHT, header.Height);
        Equal((double)rateDenominator / rateNumerator, header.FrameSeconds);
        var audioStart = stream.Position;
        LyricStream.WriteMusic(stream, clip);
        stream.WriteByte(videoWithAudio);
        stream.Position = audioStart;
        var music = LyricStream.ReadMusic(stream)!.Value;
        Equal(SAMPLE_RATE, music.Rate);
        Equal(STEREO, music.Channels);
        Equal(loopStart, music.LoopStart);
        Equal(loopEnd, music.LoopEnd);
        Equal(true, samples.SequenceEqual(music.Samples));
        Equal((int)videoWithAudio, stream.ReadByte());

        stream.Position = STREAM_START;
        LyricStream.WriteHeader(stream, LYRIC_WIDTH, LYRIC_HEIGHT, LYRIC_FPS, INTEGER_RATE_DENOMINATOR, first);
        LyricStream.WriteMusic(stream, null);
        stream.WriteByte(videoOnly);
        stream.Position = STREAM_START;
        Equal(true, first.SequenceEqual(LyricStream.ReadHeader(stream).First));
        Equal(null, LyricStream.ReadMusic(stream));
        Equal((int)videoOnly, stream.ReadByte());
    }

    internal static void InvalidLyricStream()
    {
        const int narrow = 1279, noRate = 0, loopStart = 0, loopEnd = 1, pastEnd = 2;
        const int complete = 0, missingByte = 1;
        const short left = 1, right = 2;

        static void Reject(int width, int rate, int end, int truncate = complete)
        {
            using var stream = new MemoryStream();
            var clip = new PcmClip(SAMPLE_RATE, STEREO, [left, right], loopStart, end);
            LyricStream.WriteHeader(stream, width, LYRIC_HEIGHT, rate, INTEGER_RATE_DENOMINATOR,
                new byte[LyricStream.FrameBytes(width, LYRIC_HEIGHT)]);
            LyricStream.WriteMusic(stream, clip);
            stream.SetLength(stream.Length - truncate);
            stream.Position = STREAM_START;
            var rejected = false;
            try
            {
                LyricStream.ReadHeader(stream);
                LyricStream.ReadMusic(stream);
            }
            catch (InvalidDataException) { rejected = true; }
            catch (EndOfStreamException) when (truncate != complete) { rejected = true; }

            Equal(true, rejected, (width, rate, end, truncate));
        }

        Reject(narrow, LYRIC_FPS, loopEnd);
        Reject(LYRIC_WIDTH, noRate, loopEnd);
        Reject(LYRIC_WIDTH, LYRIC_FPS, pastEnd);
        Reject(LYRIC_WIDTH, LYRIC_FPS, loopEnd, missingByte);
    }
}
