using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class ImprovementTests
{
    private const int CONFIRM = 1, NO_RESET = 0, RESET_ONCE = 1;
    private const string SETTINGS = "launcher", BLOCKED_WRITE = "rol.faster-hub.tmp";

    internal static void ShoulderNavigation()
    {
        const int next = 1, previous = -next;
        Equal(true, MenuTabs.For(false, false).SequenceEqual([Page.Settings, Page.Controls, Page.Mods, Page.Extras]));
        Equal(true, MenuTabs.For(false, true).SequenceEqual([Page.Settings, Page.Controls, Page.Extras]));
        Equal(true, MenuTabs.For(true, false).SequenceEqual([Page.Settings, Page.Extras]));
        Equal(Page.Settings, MenuTabs.Cycle(Page.Games, next, false, false));
        Equal(Page.Extras, MenuTabs.Cycle(Page.Games, previous, false, false));
        Equal(Page.Extras, MenuTabs.Cycle(Page.Settings, previous, false, true));
        Equal(Page.Settings, MenuTabs.Cycle(Page.Extras, next, false, true));
        Equal(Page.Controls, MenuTabs.Cycle(Page.Extras, previous, false, true));
        Equal(Page.Mods, MenuTabs.Cycle(Page.Extras, previous, false, false));
        Equal(Page.Extras, MenuTabs.Cycle(Page.Settings, next, true, false));
        Equal(Page.Settings, MenuTabs.Cycle(Page.Extras, next, true, false));
    }

    internal static void ChangeNotifications()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var library = new Library(root.FullName);
            var index = Array.FindIndex(Game.All, game => game.WiiU);
            var resets = NO_RESET;
            ExtraPages Open()
            {
                var page = new ExtraPages(index, null, null, () => resets++, library, advanced: true);
                return page;
            }

            void Change(ExtraPages page, Improvement item, int expected)
            {
                resets = NO_RESET;
                page.SelectRow(Array.IndexOf(page.Items, item));
                page.Move(CONFIRM, false, false, true);
                Equal(expected, resets, item);
            }

            var locked = Open();
            locked.SelectRow(Array.IndexOf(locked.Items, Improvement.HubRun));
            locked.Move(-CONFIRM, false, true, false);
            Equal(false, locked.Adjustable);
            Equal(RunSpeed.Off, locked.Values.FasterHub);
            Equal(ExtraSection.Improvement, locked.Current);
            Change(locked, Improvement.HubRun, NO_RESET);
            Change(locked, Improvement.StageRun, NO_RESET);
            Equal(true, library.RecordAwards([LyricProgress.Parse(ProgressTests.Sample())]));
            var unlocked = Open();
            unlocked.SelectRow(Array.IndexOf(unlocked.Items, Improvement.HubRun));
            unlocked.Move(-CONFIRM, false, true, false);
            Equal(RunSpeed.X200, Open().Values.FasterHub);
            unlocked.Move(CONFIRM, false, true, false);
            Equal(RunSpeed.Off, Open().Values.FasterHub);
            Equal(Improvement.HubRun, unlocked.Item);
            unlocked.SelectRow(Array.IndexOf(unlocked.Items, Improvement.Mute));
            unlocked.Move(-CONFIRM, false, true, false);
            Equal(true, Open().Values.Muted);
            unlocked.Move(CONFIRM, false, true, false);
            Equal(false, Open().Values.Muted);
            unlocked.SelectRow(Array.IndexOf(unlocked.Items, Improvement.AddOn));
            Equal(false, unlocked.Adjustable);
            unlocked.Move(CONFIRM, false, true, false);
            Equal(Improvement.AddOn, unlocked.Item);
            Change(unlocked, Improvement.HubRun, RESET_ONCE);
            Change(unlocked, Improvement.StageRun, RESET_ONCE);
            Change(unlocked, Improvement.Completion, RESET_ONCE);
            Change(unlocked, Improvement.KnucklesFix, RESET_ONCE);
            Change(unlocked, Improvement.Pause, NO_RESET);
            Change(unlocked, Improvement.Mute, NO_RESET);
            if (unlocked.Items.Contains(Improvement.Link)) Change(unlocked, Improvement.Link, NO_RESET);

            Directory.CreateDirectory(Path.Combine(root.FullName, SETTINGS, BLOCKED_WRITE));
            Change(unlocked, Improvement.HubRun, NO_RESET);
            Equal(true, unlocked.Message != null);
            Equal(RunSpeed.X125, unlocked.Values.FasterHub);
            Equal(unlocked.Values.FasterHub, Open().Values.FasterHub);
        }
        finally { root.Delete(true); }
    }
}
