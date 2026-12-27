using Boom.Formats;
using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class ModBrowserTests
{
    private const int LYRIC = 0, FIRST = 0, NEXT = 1, PREVIOUS = -1;
    private const int SINGLE = 1, NONE = 0;
    private const string NAME = "Pack", ERROR = "Invalid mod";

    private static ModEntry _Pack(int index) => new(NAME + index, NAME, string.Empty, string.Empty, string.Empty,
        false, SINGLE, NONE, null);

    internal static void ModNavigation()
    {
        var browser = new ModBrowser(LYRIC);
        browser.Reload([]);
        Equal(ModCommand.Install, browser.Command);
        Equal(false, browser.Available(ModCommand.Toggle));
        browser.Move(PREVIOUS);
        Equal(ModCommand.Refresh, browser.Command);
        var entries = Enumerable.Range(FIRST, ModBrowser.PAGE_SIZE + SINGLE).Select(_Pack).ToArray();
        browser.Reload(entries, entries[^SINGLE].Id);
        Equal(false, browser.Actions);
        Equal(ModBrowser.PAGE_SIZE, browser.Start);
        Equal(false, browser.Available(ModCommand.Lower));
        browser.Move(NEXT);
        Equal(FIRST, browser.Index);
        Equal(false, browser.Available(ModCommand.Raise));
        browser.CyclePage(PREVIOUS);
        Equal(ModBrowser.PAGE_SIZE, browser.Index);
        browser.CyclePage(NEXT);
        browser.FocusActions(true);
        Equal(ModCommand.Toggle, browser.Command);
        browser.Choose(ModCommand.Lower);
        browser.Reload([entries[NEXT], entries[FIRST]]);
        Equal(NEXT, browser.Index);
        Equal(ModCommand.Lower, browser.Command);
        Equal(false, browser.Confirm());
    }

    internal static void ModRemoval()
    {
        var browser = new ModBrowser(LYRIC);
        browser.Reload([_Pack(FIRST) with { Error = ERROR }]);
        Equal(false, browser.Confirm());
        browser.Choose(ModCommand.Remove);
        Equal(false, browser.Confirm());
        Equal(true, browser.Confirming);
        Equal(false, browser.Accept);
        Equal(false, browser.Confirm());
        Equal(false, browser.Confirming);
        Equal(false, browser.Confirm());
        browser.Accept = true;
        browser.Cancel();
        Equal(false, browser.Confirm());
        Equal(false, browser.Accept);
        browser.Accept = true;
        Equal(true, browser.Confirm());
        browser.Reload([]);
        Equal(ModCommand.Install, browser.Command);
        Equal(false, browser.Available(ModCommand.Remove));
    }
}
