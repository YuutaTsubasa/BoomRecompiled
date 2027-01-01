using System.Buffers.Binary;
using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class ProgressTests
{
    private const int SIZE = 29252, HEADER = 88, STRIDE = 24, PERCENT = 72;
    private const int TYPE = 4, VALUE = 12, LIMIT = 20, RINGS_INDEX = 1, GLYPH_INDEX = 5;
    private const uint TAG = 0x20627262, STORY = 0x10005001, RINGS = 0x10f00001, COUNT = 0x1200000, NUMBER = 0x200000;
    private const uint PREVIOUS = 0x17300000, NEXT = 0x18300000, LAST = 0x01000000, TOTAL = 48, HALF = 24;
    private const uint CHESTS = 0x10f04001, CROWNS = 0x10f02001, SHINIES = 0x10f03001;
    private const uint GLYPHS = 0x10f81001, BITS = 0x1300000, MASK = 0x3fe, GLYPH_TARGET = 9;
    private const uint TIERS = 0x10f80fe7, TEAM = 4, CHEST_GOAL = 176, SHINY_GOAL = 68, CROWN_GOAL = 198;
    private const uint COLLECTED = 21000, LEFT = 4000, EXTRA = 26000;
    private const int START = 0, HEADER_LENGTH = 92;
    private const float SCORE = .75f, DISPLAY = 75f;

    private static readonly (uint Rings, decimal Percent)[] RING_CASES =
    [
        (0, 90m), (17363, 96.95m), (24883, 99.95m), (24999, 99.99m), (25000, 100m), (EXTRA, 100m)
    ];

    private static readonly (int Offset, uint Value)[] FIELDS = [(4, SIZE), (8, 12), (12, TAG), (16, 40), (56, TAG), (60, 16), (76, TAG),
        (80, STRIDE), (84, SIZE - HEADER_LENGTH), (SIZE - sizeof(uint), TAG)];

    internal static void AchievementNavigation()
    {
        const int next = 1;
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var library = new Library(root.FullName);
            Array.ForEach(Game.Indices, index =>
            {
                var pages = new ExtraPages(index, null, null, null, library);
                var initial = pages.Current;
                Equal(Game.All[index].WiiU ? ExtraSection.Progress : ExtraSection.Guide, initial);
                pages.Move(-next, false, true, false);
                Equal(ExtraSection.Achievements, pages.Current);
                Equal(Game.All[index].WiiU || pages.Crystal, pages.Actionable);
                Equal(false, pages.CanClear);
                pages.Move(next, false, false, true);
                Equal(false, pages.Confirming);
                Equal(ExtraSection.Achievements, pages.Current);
                if (Game.All[index].WiiU) _CheckBrowsing(pages);
                pages.Move(next, false, true, false);
                Equal(initial, pages.Current);
            });
            Equal(false, root.EnumerateFileSystemInfos().Any());
        }
        finally { root.Delete(true); }
    }

    private static void _CheckBrowsing(ExtraPages pages)
    {
        const int total = 64, next = 1;
        const int steps = 16, stages = 15, areas = 12, milestones = 13, secrets = 8;
        int[] lengths = [steps, stages, areas, milestones, secrets];
        Equal(true, pages.AwardGroups.Select(group => group.Length).SequenceEqual(lengths));
        Equal(true, LyricAchievement.All.Concat(CrystalAchievement.ALL).Select(item => item.Icon)
            .Distinct().Order().SequenceEqual(Enum.GetValues<AwardIcon>()));
        Equal(true, LyricAchievement.All.All(item =>
            !string.IsNullOrWhiteSpace(item.Speaker) && !string.IsNullOrWhiteSpace(item.Scene)));
        Equal(lengths[START], pages.Row);
        pages.Scroll(int.MaxValue);
        Equal(total - next, pages.Row);
        pages.Scroll(int.MinValue);
        Equal(START, pages.Row);
        Array.ForEach(pages.AwardGroups, group =>
        {
            Equal(group, pages.ActiveGroup);
            Equal(group.Start, pages.Row);
            Equal(group.Start, pages.ScrollTop);
            Equal(START, group.Earned);
            pages.Move(next, false, false, true);
        });
        Equal(START, pages.Row);
        Array.ForEach(Enumerable.Range(START, total).ToArray(), index =>
        {
            Equal(index, pages.Row);
            Equal(index + next, LyricAchievement.All[index].Id);
            Equal(true, pages.Row >= pages.ScrollTop && pages.Row < pages.ScrollTop + ExtraPages.AWARD_ROWS);
            Equal(true, pages.ScrollTop >= pages.ActiveGroup.Start);
            Equal(true, pages.ScrollTop + ExtraPages.AWARD_ROWS <= pages.ActiveGroup.Start + pages.ActiveGroup.Length);
            pages.Move(next, true, false, false);
        });
        Equal(START, pages.Row);
        pages.Move(-next, true, false, false);
        Equal(total - next, pages.Row);
    }

    internal static byte[] Sample(uint collected = EXTRA, bool finished = true)
    {
        byte[] data = new byte[SIZE];
        void Word(int offset, uint value) => BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(offset), value);
        Array.ForEach(FIELDS, pair => Word(pair.Offset, pair.Value));
        BinaryPrimitives.WriteSingleBigEndian(data.AsSpan(PERCENT), SCORE);
        var pos = HEADER;
        void Field(uint key, uint type, uint count, uint max = START)
        {
            Word(pos, key);
            Word(pos + TYPE, type);
            Word(pos + VALUE, count);
            Word(pos + LIMIT, max);
            pos += STRIDE;
        }

        Field(STORY, PREVIOUS, LAST, HALF);
        const uint penultimate = 0x00800000;
        Field(STORY, NEXT, finished ? LAST : penultimate, HALF);
        Field(RINGS, NUMBER, collected);
        Field(CHESTS, COUNT, CHEST_GOAL, CHEST_GOAL);
        Field(CROWNS, COUNT, CROWN_GOAL, CROWN_GOAL);
        Field(SHINIES, COUNT, SHINY_GOAL, SHINY_GOAL);
        Field(GLYPHS, BITS, MASK, GLYPH_TARGET);
        Array.ForEach(Enumerable.Range(START, (int)TEAM).ToArray(), n => Field(TIERS + (uint)n, NUMBER, TEAM));

        return data;
    }

    internal static void Goals()
    {
        const int rings = HEADER + STRIDE * 2;
        var data = Sample(COLLECTED);
        void Word(int offset, uint value) => BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(offset), value);
        var parsed = LyricProgress.Parse(data)!;
        Equal(DISPLAY, parsed.Percentage);
        Equal(TOTAL, parsed.Goals[START].Count);
        Equal(LEFT, parsed.Goals[RINGS_INDEX].Remaining);
        Equal(GLYPH_TARGET, parsed.Goals[GLYPH_INDEX].Count);
        Equal(true, parsed.Goals.Where(goal => goal.Remaining > START).Single() == parsed.Goals[RINGS_INDEX]);
        Array.ForEach(RING_CASES, sample =>
        {
            Word(rings + VALUE, sample.Rings);
            var progress = LyricProgress.Parse(data)!;
            Equal(sample.Percent, progress.AccuratePercentage);
            Equal(DISPLAY, progress.Percentage);
        });
        SlotTests.Display(data);
        Equal((uint)START, LyricProgress.Parse(data)!.Goals[RINGS_INDEX].Remaining);
        Equal(null, LyricProgress.Parse(data[..HEADER]));
        BinaryPrimitives.WriteSingleBigEndian(data.AsSpan(PERCENT), float.NaN);
        Equal(null, LyricProgress.Parse(data));
        BinaryPrimitives.WriteSingleBigEndian(data.AsSpan(PERCENT), SCORE);
        const int finalRecord = SIZE - sizeof(uint) - STRIDE;
        data.AsSpan(rings, STRIDE).CopyTo(data.AsSpan(finalRecord));
        Equal(null, LyricProgress.Parse(data));
    }

    internal static void AchievementRewards()
    {
        const int step = 1;
        const uint almost = 24999;
        const string first = "game_01.sav", last = "game_03.sav";
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var library = new Library(root.FullName);
            var folder = root.FullName;
            var slot = Path.Combine(folder, last);
            var index = Array.FindIndex(Game.All, game => game.WiiU);
            ExtraPages Open(ExtraSection section)
            {
                var page = new ExtraPages(index, folder, null, null, new Library(folder));
                page.Select(Array.IndexOf(page.Sections, section));
                return page;
            }

            library.SaveFasterHub(RunSpeed.X150);
            library.SaveFasterStage(RunSpeed.X175);
            File.WriteAllBytes(slot, Sample(finished: false));
            File.WriteAllBytes(Path.Combine(folder, first), []);
            var page = Open(ExtraSection.Improvement);
            Equal(LyricAwards.None, page.Awards);
            Array.ForEach(new[] { Improvement.HubRun, Improvement.StageRun }, item =>
            {
                page.SelectRow(Array.IndexOf(page.Items, item));
                Equal(false, page.Actionable);
                page.Move(step, false, false, true);
            });
            Equal(RunSpeed.Off, library.Movement.Hub);
            Equal(RunSpeed.Off, library.Movement.Stage);
            var partial = Sample(almost);
            const float roundedFull = 1;
            BinaryPrimitives.WriteSingleBigEndian(partial.AsSpan(PERCENT), roundedFull);
            File.WriteAllBytes(Path.Combine(folder, first), partial);
            page = Open(ExtraSection.Improvement);
            Equal(LyricAwards.Story, page.Awards);
            Equal(RunSpeed.X150, page.Values.FasterHub);
            Equal(RunSpeed.Off, page.Values.FasterStage);
            Equal(true, page.Locked(Improvement.StageRun));
            File.WriteAllBytes(slot, Sample());
            page = Open(ExtraSection.Achievements);
            Equal(LyricAwards.Complete, page.Awards);
            Equal(RunSpeed.X175, page.Values.FasterStage);
            Equal(false, page.CanClear);
            Array.ForEach(page.AwardGroups, _ => page.Move(step, false, false, true));
            Equal(START, page.Row);
            Equal(false, page.Confirming);
            page.Move(-step, true, false, false);
            Equal(true, page.CanClear);
            File.Delete(slot);
            Equal(LyricAwards.Complete, Open(ExtraSection.Achievements).Awards);
            page.Move(step, false, false, true);
            Equal(true, page.Confirming);
            Equal(false, page.Accept);
            page.Scroll(int.MinValue);
            page.SelectRow(START);
            page.Select(START);
            Equal(true, page.CanClear);
            page.Resolve(true);
            Equal(LyricAwards.Complete, library.Awards);
            void Clear()
            {
                page.SelectRow(LyricAchievement.All.Length);
                page.Move(step, false, false, true);
                page.Accept = true;
                page.Resolve(true);
            }

            Clear();
            Equal(LyricAwards.Story, library.Awards);
            Equal(true, File.ReadAllBytes(Path.Combine(folder, first)).SequenceEqual(partial));
            File.Delete(Path.Combine(folder, first));
            Equal(LyricAwards.Story, Open(ExtraSection.Achievements).Awards);
            Clear();
            Equal(LyricAwards.None, library.Awards);
            Equal(false, page.HasAwards);
            Equal(false, page.CanClear);
            Equal(START, page.Row);
            Equal(RunSpeed.Off, library.Movement.Hub);
            Equal(RunSpeed.Off, library.Movement.Stage);
        }
        finally { root.Delete(true); }
    }
}
