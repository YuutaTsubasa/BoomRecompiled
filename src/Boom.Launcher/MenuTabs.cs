namespace Boom.Launcher;

internal enum Page { Games, Settings, Controls, Mods, Extras, Title }

internal static class MenuTabs
{
    private static readonly Page[] MOBILE = [Page.Games, Page.Settings, Page.Extras];
    private static readonly Page[] PAUSE = [Page.Games, Page.Settings, Page.Controls, Page.Extras];
    private static readonly Page[] DESKTOP = [Page.Games, Page.Settings, Page.Controls, Page.Mods, Page.Extras];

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
        int Step(int from) => (from + delta + pages.Length) % pages.Length;
        var next = Step(index);
        return pages[next] == Page.Games ? pages[Step(next)] : pages[next];
    }
}
