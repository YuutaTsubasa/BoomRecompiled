using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class DisplayTests
{
    internal static void LayoutSelection()
    {
        const int previous = -1;
        const string side = "sidebyside", unknown = "invalid", outOfRange = "42";
        Equal(ScreenMode.Single, ScreenLayout.Parse(null));
        Equal(ScreenMode.SideBySide, ScreenLayout.Parse(side));
        Equal(ScreenMode.Inset, ScreenLayout.Parse(unknown, ScreenMode.Inset));
        Equal(ScreenMode.Single, ScreenLayout.Parse(outOfRange));
        Equal(ScreenMode.Inset, ScreenMode.Single.Next());
        Equal(ScreenMode.SideBySide, ScreenMode.Inset.Next());
        Equal(ScreenMode.Single, ScreenMode.SideBySide.Next());
        Equal(ScreenMode.SideBySide, ScreenMode.Single.Next(previous));
    }

    internal static void Letterboxing()
    {
        const int fullWidth = 1920, fullHeight = 1080, square = 720, wide = 2560;
        const float origin = 0, enlarged = 1.5f, reduced = 0.5625f, vertical = 157.5f, horizontal = 320;
        Equal((origin, origin, enlarged), ScreenLayout.Fit(fullWidth, fullHeight));
        Equal((origin, vertical, reduced), ScreenLayout.Fit(square, square));
        Equal((horizontal, origin, enlarged), ScreenLayout.Fit(wide, fullHeight));
    }
}
