using Boom.Ctr;
using static Boom.Tests.Check;
using Screens = Boom.Ctr.ScreenComposition;

namespace Boom.Tests;

internal static class CtrWideTests
{
    internal static void CaptionAnchors()
    {
        const int stride = 4, glyph = 6, letters = 5, sprite = 4;
        const float origin = 0, unit = 1, edge = .75f, margin = .96f, background = 1.28f;
        float[] matrix = [origin, unit, origin, origin, unit, origin, origin, origin, origin, origin, unit, origin, origin, origin, origin, unit];
        bool Centered(float left, float right, int count)
        {
            var positions = Enumerable.Range(0, count)
                .SelectMany(index => new[] { index == 0 ? left : right, origin, origin, unit }).ToArray();
            return Screens.CenteredCaption(matrix, positions, stride, count);
        }

        const float initial = .10f, inside = .30f, crossing = .36f, peak = .40f;
        float[] sizes = [initial, inside, crossing, peak, inside];
        Array.ForEach(sizes, size => Equal(true, Centered(-size, size, letters * glyph)));
        Equal(false, Centered(edge, margin, glyph));
        Equal(false, Centered(-margin, -edge, glyph));
        Equal(false, Centered(-background, background, letters * glyph));
        Equal(false, Centered(-edge, edge, sprite));
    }

    private static void _Stage()
    {
        const int lower = 320, top = 400, lcdHeight = 240;
        const int timer = 180, timerWidth = 40, rings = 805, ringWidth = 35, frame = 500;
        const uint white = 0xffffff, gold = 0xffb000, blue = 0x0055ff;
        Screens.Mode = ScreenMode.Single;
        Screens.FireAndIce = false;
        var upper = new uint[top * lcdHeight];
        var touch = new uint[lower * lcdHeight];
        Array.Fill(upper, white, timer, timerWidth);
        Array.Fill(upper, gold, rings, ringWidth);
        Array.Fill(touch, blue);
        Screens.Observe(upper, touch, frame);
    }

    internal static void Visibility()
    {
        const uint setup = 0x125014, camera = 0x23D0B8, perspective = 0x18C3D4;
        const uint update = 0x1AD58C;
        const int aspect = 1, far = 3, native = 1200, normal = 1280, wide = 1680, height = 720;
        const float top = 400f / 240f, bottom = 320f / 240f, scene = 275f, hud = 100f;
        uint[] functions = [perspective, camera];
        float Frustum(uint caller = setup, float ratio = top, float depth = scene)
        {
            var cpu = new Cpu();
            cpu.SetFs(aspect, ratio);
            cpu.SetFs(far, depth);
            CrystalVisibility.Adjust(cpu, caller);
            return cpu.Fs(aspect);
        }

        var saved = (Screens.Mode, Screens.ViewWidth, Screens.FireAndIce);
        try
        {
            _Stage();
            Screens.ViewWidth = Screens.ORIGINAL_WIDTH;
            CrystalVisibility.Configure(true, functions);
            Equal(top / ((float)native / normal), Frustum());
            Screens.ViewWidth = wide;
            Equal((float)wide / height, Frustum());
            Equal(top, Frustum(update));
            Equal(top, Frustum(depth: hud));
            Equal(bottom, Frustum(ratio: bottom));
            Screens.Mode = ScreenMode.SideBySide;
            Screens.ViewWidth = Screens.ORIGINAL_WIDTH;
            Equal(top, Frustum());
            Screens.Mode = ScreenMode.Single;
            Screens.ViewWidth = wide;
            CrystalVisibility.Configure(true, [camera]);
            Equal(top, Frustum());
            CrystalVisibility.Configure(false, functions);
            Equal(top, Frustum());
        }
        finally
        {
            CrystalVisibility.Configure(false, []);
            (Screens.Mode, Screens.ViewWidth, Screens.FireAndIce) = saved;
        }
    }

    internal static void Layout()
    {
        const int width = 1680, height = 720, normal = 1280, lower = 320, lcdHeight = 240;
        const float origin = 0, unit = 1, native = 1200;
        const int buttonX = 1200, buttonY = 650, centerY = 360;
        const int left = 20, center = 620, right = 1220, size = 40, shift = width - normal, middleShift = 200;
        const int upperRow = 12, lowerRow = 668;
        Array.ForEach(new[] { upperRow, lowerRow }, y =>
        {
            Screens.Rect Box(int x) => new(x, y, size, size);
            Equal(Box(left), Screens.Anchor(Box(left), width));
            Equal(Box(center + middleShift), Screens.Anchor(Box(center), width));
            Equal(Box(right + shift), Screens.Anchor(Box(right), width));
        });

        var saved = (Screens.Mode, Screens.ViewWidth, Screens.FireAndIce);
        try
        {
            _Stage();
            Equal(native / normal, Screens.Projection);
            Equal(true, Screens.Map(buttonX, buttonY, out var sx, out var sy));

            Screens.ViewWidth = width;
            Equal((origin, origin, unit), Screens.Fit(width, height, Screens.Current));
            Equal(native / width, Screens.Projection);
            Equal(unit - (float)normal / width, Screens.HudOffset);
            Equal(false, Screens.Map(buttonX, buttonY, out _, out _));
            Equal(true, Screens.Map(buttonX + width - normal, buttonY, out var tx, out var ty));
            Equal((sx, sy), (tx, ty));

            Screens.Mode = ScreenMode.SideBySide;
            Equal(native / (width - lower), Screens.Projection);
            Equal(true, Screens.Map(width - lower, centerY, out _, out _));
            Screens.Mode = ScreenMode.DualFullscreen;
            Equal((origin, origin, unit), Screens.Fit(width, height, Screens.UPPER));
            Equal((origin, origin, unit), Screens.Fit(lower, lcdHeight, Screens.LOWER));
        }
        finally { (Screens.Mode, Screens.ViewWidth, Screens.FireAndIce) = saved; }
    }
}
