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
