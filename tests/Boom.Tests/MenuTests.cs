using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class MenuTests
{
    private const ulong DOWN = 1000, SECOND = 1050, HELD = 1250, UP = 1300, RELEASED = 1500;
    private const int VOLUME = 95, ZONE = 20, FULL = 100, MINIMUM = 0, MAX_ZONE = 50, MANY = 40;

    internal static void StickChords()
    {
        void Both(bool left, bool open)
        {
            var pad = new StickPress();
            Equal(false, pad.Change(left, true, DOWN, open, out _));
            Equal(false, pad.Pressed(left, SECOND));
            Equal(true, pad.Change(!left, true, SECOND, open, out _));
            Equal(false, pad.Change(!left, true, HELD, !open, out _));
            Equal(false, pad.Pressed(left, HELD));
            Equal(false, pad.Pressed(!left, HELD));
            Equal(false, pad.Change(left, false, HELD, !open, out var first));
            Equal(false, pad.Change(!left, true, HELD, !open, out _));
            Equal(false, pad.Change(!left, false, UP, !open, out var last));
            Equal(false, first || last);
        }

        Both(true, true);
        Both(false, true);
        Both(true, false);
        Both(false, false);
    }

    internal static void SeparateSticks()
    {
        var pad = new StickPress();
        var other = new StickPress();
        Equal(false, pad.Change(true, true, DOWN, false, out _));
        Equal(false, other.Change(false, true, DOWN, false, out _));
        Equal(true, pad.Pressed(true, HELD));
        Equal(true, other.Pressed(false, HELD));
        Equal(false, other.Change(false, false, UP, false, out var expand));
        Equal(true, expand);
        Equal(false, pad.Change(true, false, UP, false, out _));
        Equal(false, pad.Pressed(true, UP));
        Equal(false, pad.Change(true, true, UP, false, out _));
        Equal(false, pad.Change(true, false, UP, false, out _));
        Equal(true, pad.Pressed(true, UP));
        Equal(false, pad.Pressed(true, RELEASED));
    }

    internal static void MenuNavigation()
    {
        var menu = new GameMenu { Expanded = true };
        menu.Key(MenuKey.Accept);
        Equal(false, menu.Open);
        menu.Key(MenuKey.Toggle);
        menu.Key(MenuKey.Right);
        Equal(ScreenMode.Inset, menu.Mode);
        Equal(false, menu.Expanded);
        menu.Key(MenuKey.Down);
        menu.Key(MenuKey.Accept);
        Equal(true, menu.Expanded);
        menu.Key(MenuKey.Down);
        menu.Key(MenuKey.Left);
        Equal(VOLUME, menu.Volume);
        Array.ForEach(new int[MANY], _ => menu.Key(MenuKey.Right));
        Equal(FULL, menu.Volume);
        menu.Key(MenuKey.Down);
        menu.Key(MenuKey.Right);
        Equal(ZONE, menu.Zone);
        Array.ForEach(new int[MANY], _ => menu.Key(MenuKey.Right));
        Equal(MAX_ZONE, menu.Zone);
        Array.ForEach(new int[MANY], _ => menu.Key(MenuKey.Left));
        Equal(MINIMUM, menu.Zone);
        menu.Key(MenuKey.Back);
        Equal(false, menu.Open);
        menu.Key(MenuKey.Toggle);
        Equal(MenuRow.Layout, menu.Row);
        menu.Key(MenuKey.Back);
        Equal(false, menu.Open);
    }

    internal static void SettingsClicks()
    {
        const int left = 646, right = 946, back = 104, badge = 640, volume = 375, gap = 416, quit = 535;
        var menu = new GameMenu();
        menu.Key(MenuKey.Toggle);
        menu.ClickTv(left, volume);
        Equal(MenuRow.Volume, menu.Row);
        Equal(VOLUME, menu.Volume);
        menu.ClickTv(right, gap);
        Equal(VOLUME, menu.Volume);
        menu.ClickTv(right, volume);
        Equal(FULL, menu.Volume);
        menu.ClickTv(right, quit);
        Equal(true, menu.Confirm);
        menu.ClickTv(back, badge);
        Equal(false, menu.Confirm);
        Equal(true, menu.Open);
        menu.ClickTv(back, badge);
        Equal(false, menu.Open);
    }

    internal static void MenuExit()
    {
        var menu = new GameMenu();
        menu.Key(MenuKey.Toggle);
        menu.Key(MenuKey.Up);
        Equal(MenuRow.Leave, menu.Row);
        menu.Key(MenuKey.Accept);
        Equal(true, menu.Confirm);
        Equal(false, menu.Exit);
        menu.Key(MenuKey.Back);
        Equal(true, menu.Open);
        Equal(false, menu.Confirm);
        menu.Click(MenuRow.Layout, false);
        Equal(false, menu.Confirm);
        menu.Click(MenuRow.Leave, false);
        Equal(true, menu.Confirm);
        menu.Click(MenuRow.Leave, false);
        Equal(true, menu.Exit);
    }
}
