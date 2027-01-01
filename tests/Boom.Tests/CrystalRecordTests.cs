using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class CrystalRecordTests
{
    private const int FIRST = 0, STEP = 1, TOTAL = 50, LAST_MAIN = 44, META = 45, SECRET = 46;
    private const int START = 10, STAGES = 18, MASTERY = 8, MILESTONES = 9, SECRETS = 5;
    private const string BROKEN = "not a record", DIRECTORY = "launcher";

    internal static void Catalog()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var library = new Library(root.FullName);
            int game = Array.FindIndex(Game.All, item => item.Id == MenuPipe.CRYSTAL);
            var page = new ExtraPages(game, null, null, null, library);
            page.Select(Array.IndexOf(page.Sections, ExtraSection.Achievements));
            int[] lengths = [START, STAGES, MASTERY, MILESTONES, SECRETS];
            Equal(true, page.Browsing && !page.HasAwards);
            Equal(true, page.AwardGroups.Select(g => g.Length).SequenceEqual(lengths));
            Equal(TOTAL, page.Catalog.Length);
            Equal(TOTAL, page.AwardDetails.Length);
            Array.ForEach(page.Catalog, item =>
            {
                Equal(page.Row + STEP, item.Id);
                Equal(true, item.Title.Length > FIRST && item.Task.Length > FIRST && item.Speaker.Length > FIRST && item.Scene.Length > FIRST);
                Equal(true, page.ScrollTop >= page.ActiveGroup.Start && page.Row >= page.ScrollTop);
                Equal(true, page.Row < page.ScrollTop + ExtraPages.AWARD_ROWS);
                Equal(true, page.ScrollTop + ExtraPages.AWARD_ROWS <= page.ActiveGroup.Start + page.ActiveGroup.Length);
                page.Move(STEP, true, false, false);
            });
            Equal(FIRST, page.Row);
            Array.ForEach(page.AwardGroups, group =>
            {
                Equal(group.Start, page.Row);
                page.Move(STEP, false, false, true);
            });
            Equal(FIRST, page.Row);
            _IsolatedReset(root.FullName, game, library);
        }
        finally { root.Delete(true); }
    }

    private static void _IsolatedReset(string folder, int game, Library library)
    {
        var path = Path.Combine(folder, DIRECTORY, HandheldSet.CRYSTAL.FileName);
        var lyric = Path.Combine(folder, DIRECTORY, LyricRecord.FILE_NAME);
        Equal(true, LyricRecord.Update(lyric, [LyricAchievement.STORY], FIRST, false, out _, out _));
        var before = File.ReadAllText(lyric);
        Equal(true, HandheldRecord.Update(HandheldSet.CRYSTAL, path, [STEP, SECRET], false, out _, out _));
        var page = new ExtraPages(game, null, null, null, library);
        page.Select(Array.IndexOf(page.Sections, ExtraSection.Achievements));
        Equal(STEP + STEP, page.EarnedCount);
        page.SelectRow(TOTAL);
        page.Move(STEP, false, false, true);
        Equal(true, page.Confirming && page.CanClear);
        page.Resolve(false);
        Equal(STEP + STEP, page.EarnedCount);
        page.Move(STEP, false, false, true);
        page.Accept = true;
        page.Resolve(true);
        Equal(false, page.HasAwards);
        Equal(FIRST, page.EarnedCount);
        Equal(before, File.ReadAllText(lyric));
    }

    internal static void Persistence()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(root.FullName, HandheldSet.CRYSTAL.FileName);
            Equal(true, HandheldRecord.Update(HandheldSet.CRYSTAL, path, [META, SECRET, SECRET, FIRST, TOTAL + STEP], false, out var record, out var added));
            Equal(true, record.Has(SECRET) && !record.Has(META));
            Equal(STEP, added.Length);
            var goals = Enumerable.Range(STEP, LAST_MAIN).ToArray();
            Equal(true, HandheldRecord.Update(HandheldSet.CRYSTAL, path, goals, false, out record, out added));
            Equal(true, record.Has(META) && record.Has(SECRET));
            Equal(META, added.Length);
            Equal(true, HandheldRecord.Update(HandheldSet.CRYSTAL, path, goals, false, out _, out added));
            Equal(FIRST, added.Length);
            File.WriteAllText(path, BROKEN);
            Equal(false, HandheldRecord.Update(HandheldSet.CRYSTAL, path, [STEP], false, out _, out _));
            Equal(BROKEN, File.ReadAllText(path));
            Equal(true, HandheldRecord.Update(HandheldSet.CRYSTAL, path, [STEP], true, out record, out _));
            Equal(true, record.Has(STEP) && !record.Has(META));
        }
        finally { root.Delete(true); }
    }
}
