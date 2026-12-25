using System.Runtime.CompilerServices;
using Boom.Launcher;
using Boom.Titles;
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
}
