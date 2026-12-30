using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class ImprovementTests
{
    private const int CONFIRM = 1, NO_RESET = 0, RESET_ONCE = 1;
    private const string SETTINGS = "launcher", BLOCKED_WRITE = "rol.faster-hub.tmp";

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
                var page = new ExtraPages(index, null, null, () => resets++, library);
                page.Select(Array.IndexOf(page.Sections, ExtraSection.Improvement));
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
            Change(locked, Improvement.HubRun, NO_RESET);
            Change(locked, Improvement.StageRun, NO_RESET);
            Equal(true, library.RecordAwards([LyricProgress.Parse(ProgressTests.Sample())]));
            var unlocked = Open();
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
