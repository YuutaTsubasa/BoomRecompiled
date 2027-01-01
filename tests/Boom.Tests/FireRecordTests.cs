using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class FireRecordTests
{
    private const int FIRST = 0, STEP = 1, SECOND = 2, TOTAL = 100, REGULAR = 94, SET = 95, SECRET = 96;
    private const int INTRO = 10, CLEAR = 54, COLLECTION = 20, MILESTONE = 11, SECRETS = 5;
    private const int LIMIT = 64;
    private const string DIRECTORY = "launcher", PROGRESS = "94 / 94";

    internal static void Run()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var library = new Library(root.FullName);
            int game = Array.FindIndex(Game.All, item => !item.WiiU && item.Id != MenuPipe.CRYSTAL);
            var page = new ExtraPages(game, null, null, null, library);
            page.Select(Array.IndexOf(page.Sections, ExtraSection.Achievements));
            Equal(true, page.Fire && page.Browsing && !page.HasAwards);
            int[] lengths = [INTRO, CLEAR, COLLECTION, MILESTONE, SECRETS];
            Equal(true, lengths.SequenceEqual(page.AwardGroups.Select(group => group.Length)));
            Equal(TOTAL, page.Catalog.Select(item => item.Title).Distinct().Count());
            Equal(TOTAL, page.AwardDetails.Length);
            Array.ForEach(page.Catalog, item =>
            {
                Equal(page.Row + STEP, item.Id);
                Equal(true, item.Title.Length is > FIRST and <= LIMIT && item.Scene.Length > FIRST &&
                    item.Speaker.Length > FIRST && item.Task.Length > FIRST);
                Equal(true, page.ScrollTop >= page.ActiveGroup.Start && page.Row >= page.ScrollTop);
                Equal(true, page.Row < page.ScrollTop + ExtraPages.AWARD_ROWS);
                page.Move(STEP, true, false, false);
            });
            Equal(FIRST, page.Row);
            Array.ForEach(page.AwardGroups, group =>
            {
                Equal(group.Start, page.Row);
                page.Move(STEP, false, false, true);
            });
            Equal(FIRST, page.Row);
            _Record(root.FullName, game, library);
        }
        finally { root.Delete(true); }
    }

    private static void _Record(string root, int game, Library library)
    {
        var fire = HandheldSet.FIRE;
        var other = HandheldSet.CRYSTAL;
        var file = Path.Combine(root, DIRECTORY, fire.FileName);
        var crystal = Path.Combine(root, DIRECTORY, other.FileName);
        var lyric = Path.Combine(root, DIRECTORY, LyricRecord.FILE_NAME);
        Equal(true, HandheldRecord.Update(other, crystal, [STEP], false, out _, out _));
        Equal(true, LyricRecord.Update(lyric, [LyricAchievement.STORY], FIRST, false, out _, out _));
        var a = File.ReadAllText(crystal);
        var b = File.ReadAllText(lyric);
        Equal(true, HandheldRecord.Update(fire, file, [SECRET, SET, TOTAL, TOTAL + STEP], false, out _, out var added));
        Equal(SECOND, added.Length);
        int[] goals = Enumerable.Range(STEP, REGULAR).ToArray();
        Equal(true, HandheldRecord.Update(fire, file, goals, false, out var record, out added));
        Equal(SET, added.Length);
        Equal(true, record.Has(SET) && record.Has(TOTAL));
        Equal(true, HandheldRecord.Update(fire, file, goals, false, out _, out added));
        Equal(FIRST, added.Length);

        var page = new ExtraPages(game, null, null, null, library);
        page.Select(Array.IndexOf(page.Sections, ExtraSection.Achievements));
        Equal(PROGRESS, page.AwardDetails[SET - STEP]);
        Equal(SET + SECOND, page.EarnedCount);
        page.SelectRow(TOTAL);
        page.Move(STEP, false, false, true);
        Equal(true, page.CanClear && page.Confirming);
        page.Accept = true;
        page.Resolve(true);
        Equal(false, page.HasAwards);
        Equal(a, File.ReadAllText(crystal));
        Equal(b, File.ReadAllText(lyric));
    }
}
