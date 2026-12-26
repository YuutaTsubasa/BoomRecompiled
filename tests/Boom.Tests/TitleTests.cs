extern alias TitleLibrary;

global using Titles = TitleLibrary::Boom.Titles;
using System.Runtime.CompilerServices;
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

    internal static void LyricPlayback()
    {
        using var stream = new MemoryStream();
        short[] samples = [-123, 456, 0, 0, short.MinValue, short.MaxValue];
        var clip = new PcmClip(32000, 2, samples, 1, 3);
        LyricStream.WriteHeader(stream, 1280, 720, 30000, 1001, clip);
        stream.WriteByte(42);
        stream.Position = 0;
        var header = LyricStream.ReadHeader(stream);
        Equal(1280, header.Width);
        Equal(720, header.Height);
        Equal(1001d / 30000, header.FrameSeconds);
        var music = header.Music!.Value;
        Equal(32000, music.Rate);
        Equal(2, music.Channels);
        Equal(1, music.LoopStart);
        Equal(3, music.LoopEnd);
        Equal(true, samples.SequenceEqual(music.Samples));
        Equal(42, stream.ReadByte());

        stream.Position = 0;
        LyricStream.WriteHeader(stream, 1280, 720, 30, 1, null);
        stream.WriteByte(17);
        stream.Position = 0;
        Equal(null, LyricStream.ReadHeader(stream).Music);
        Equal(17, stream.ReadByte());
    }

    internal static void InvalidLyricStream()
    {
        static void Reject(int width, int rate, int end, int truncate = 0)
        {
            using var stream = new MemoryStream();
            LyricStream.WriteHeader(stream, width, 720, rate, 1, new PcmClip(32000, 2, [1, 2], 0, end));
            stream.SetLength(stream.Length - truncate);
            stream.Position = 0;
            try { LyricStream.ReadHeader(stream); }
            catch (InvalidDataException) { return; }
            catch (EndOfStreamException) when (truncate != 0) { return; }
            throw new InvalidOperationException("Accepted invalid RoL media.");
        }

        Reject(1279, 30, 1);
        Reject(1280, 0, 1);
        Reject(1280, 30, 2);
        Reject(1280, 30, 1, 1);
    }
}
