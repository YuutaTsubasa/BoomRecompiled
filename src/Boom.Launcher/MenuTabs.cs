namespace Boom.Launcher;

internal enum Page { Games, Settings, Controls, Mods, Extras, Title }

internal static class MenuTabs
{
    private static readonly Page[] MOBILE = [Page.Settings, Page.Extras];
    private static readonly Page[] PAUSE = [Page.Settings, Page.Controls, Page.Extras];
    private static readonly Page[] DESKTOP = [Page.Settings, Page.Controls, Page.Mods, Page.Extras];

    internal static Page[] For(bool mobile, bool playing) => (mobile, playing) switch
    {
        (true, _) => MOBILE,
        (_, true) => PAUSE,
        _ => DESKTOP
    };

    internal static Page Cycle(Page current, int delta, bool mobile, bool playing)
    {
        var pages = For(mobile, playing);
        var index = Array.IndexOf(pages, current);
        if (index < 0) return delta < 0 ? pages[^1] : pages[0];

        return pages[(index + delta + pages.Length) % pages.Length];
    }
}
