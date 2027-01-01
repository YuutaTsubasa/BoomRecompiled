using System.Buffers.Binary;
using System.Numerics;

namespace Boom.Launcher;

internal sealed class LyricProgress
{
    internal readonly record struct Goal(string Name, uint Count, uint Target, int Weight)
    {
        internal uint Remaining => Target - Math.Min(Count, Target);
    }

    internal readonly record struct Area(int Id, Goal Crowns, Goal Shinies, Goal Chests)
    {
        internal bool Complete => Crowns.Remaining == EMPTY && Shinies.Remaining == EMPTY && Chests.Remaining == EMPTY;
    }

    private readonly record struct Region(int Id, uint Code, uint Crowns, uint Shinies, uint Chests);

    internal bool StoryFinished => Goals[STORY_INDEX].Remaining == EMPTY;
    internal bool Complete => AccuratePercentage == PERCENT_SCALE;
    internal bool ChefComplete { get; }
    internal bool TownRepaired { get; }
    internal float Percentage { get; }
    internal decimal AccuratePercentage { get; }
    internal Goal[] Goals { get; }
    internal IReadOnlyList<Area> Areas { get; }
    internal IReadOnlyList<int> Earned { get; }

    internal const string OPTION = "--completion-setting";
    internal const string SETTING = "accurate-completion";
    private const int EMPTY = 0, FULL = 1, STORY_INDEX = 0, FIRST_SLOT = 1;
    private const int RING_INDEX = 1, CHEST_INDEX = 2, SHINY_INDEX = 3, CROWN_INDEX = 4, TEAM_INDEX = 6;
    internal const int FILE_COUNT = 3;
    private const string FILE_NAME = "game_{0:00}.sav";
    private const int LENGTH = 29252, START = 88, RECORD_SIZE = 24, TAG = 0x20627262, PERCENT = 72;
    private const int TYPE = 4, FLAGS = 8, VALUE = 12, LIMIT = 20, PERCENT_SCALE = 100;
    private const int LOCATION = 68;
    private const uint EXCAVATION_SITE = 1, WEAPON_MAP = 13, RING_MILESTONE = 1000;
    private const int FIRST_RING = 1, FIRST_CHEST = 8, FIRST_SHINY = 14, FIRST_UPGRADE = 15, FIRST_TRADE = 16, WEAPON_RETURN = 20;
    private const int RING_AWARD = 44, RING_COMPLETE = 45, STORY_AWARD = 54, FULL_AWARD = 55;
    private const decimal TARGET_COMMON_MULTIPLE = 84150000m;
    private const int MAIN_WEIGHT = 40, OTHER_WEIGHT = 10;
    private const uint MAIN = 0x10005001, FIRST = 0x17300000, SECOND = 0x18300000, HALF = 24;
    private const uint STAGE_MASK = 0x1fffffe, GLYPH_MASK = 0x3fe, TOTAL_STAGES = 48;
    private const uint COUNTER = 0x01200000, VALUE_TYPE = 0x200000, GLYPH_TYPE = 0x01300000;
    private const uint RINGS = 0x10f00001, CHESTS = 0x10f04001, SHINIES = 0x10f03001, CROWNS = 0x10f02001;
    private const uint GLYPHS = 0x10f81001, TIER_START = 0x10f80fe7;
    private const uint SHINY_CONVERTED = 0x20f03000, TRADE_TYPE = 0x00400001;
    private const uint CHEF_QUEST = 0x200200f0, CHEF_COMPLETE = 0x02300004;
    private const uint TOWN_IMPROVEMENTS = 0x100210f1, REPAIRS = 7;
    private const uint RING_GOAL = 25000, CHEST_GOAL = 176, SHINY_GOAL = 68, CROWN_GOAL = 198, GLYPH_GOAL = 9;
    private const int TEAM = 4, TIER_MAX = 4, UPGRADES = TEAM * TIER_MAX;
    private const string STORY = "Story progress", RING_LABEL = "Total Rings Collected", CHEST_LABEL = "Robot Scrap Chests";
    private const string SHINY_LABEL = "Shinies", CROWN_LABEL = "Crowns (excl. Shinies)", GLYPH_LABEL = "Power Glyphs", TEAM_LABEL = "Team Upgrades";
    private static readonly (int Id, uint Stage)[] ROUTE =
    [
        (11, 11), (17, 1), (18, 8), (19, 12), (21, 19), (22, 22), (23, 27), (24, 32),
        (25, 35), (26, 36), (27, 41), (28, 43), (29, 45), (30, 46), (31, 48)
    ];
    private static readonly (int Id, decimal Percent)[] MILESTONES = [(51, 25), (52, 50), (53, 75)];
    private static readonly Region[] REGIONS =
    [
        new(32, 0x10, 15, 2, 15), new(33, 0xf0, 27, 10, 20), new(34, 0x11, 16, 4, 17),
        new(35, 0x12, 12, 4, 9), new(36, 0x13, 22, 3, 19), new(37, 0xf1, 19, 15, 22),
        new(38, 0xf2, 8, 5, 12), new(39, 0x14, 13, 5, 13), new(40, 0x15, 17, 5, 12),
        new(41, 0x16, 21, 6, 20), new(42, 0x18, 12, 5, 9), new(43, 0x19, 16, 4, 8)
    ];
    private static readonly (int Offset, uint Expected)[] HEADER =
    [
        (4, LENGTH), (8, 12), (12, TAG), (16, 40), (56, TAG), (60, 16), (76, TAG),
        (80, RECORD_SIZE), (84, LENGTH - START - sizeof(uint)), (LENGTH - sizeof(uint), TAG)
    ];

    private LyricProgress(float percentage, Goal[] goals, Func<uint, uint, uint?, uint?> lookup, uint location)
    {
        const decimal highestIncomplete = 99.99m;
        const int digits = 2;
        Percentage = percentage;
        Goals = goals;
        Areas = REGIONS.Select(region => _Area(region, goals, lookup)).OfType<Area>().ToArray();
        ChefComplete = lookup(CHEF_QUEST, CHEF_COMPLETE, FULL) == FULL;
        TownRepaired = lookup(TOWN_IMPROVEMENTS, COUNTER, REPAIRS) == REPAIRS;
        var total = goals.Sum(goal => goal.Weight * (TARGET_COMMON_MULTIPLE / goal.Target) *
            (goal.Target - goal.Remaining)) / TARGET_COMMON_MULTIPLE;
        AccuratePercentage = goals.All(goal => goal.Remaining == EMPTY)
            ? PERCENT_SCALE
            : Math.Min(highestIncomplete, Math.Round(total, digits, MidpointRounding.AwayFromZero));
        var traded = lookup(SHINY_CONVERTED, TRADE_TYPE, FULL);
        Earned = _Earned(total, location, traded is > EMPTY && traded <= goals[SHINY_INDEX].Count);
    }

    private int[] _Earned(decimal total, uint location, bool traded)
    {
        var story = Goals[STORY_INDEX].Count;
        var rings = Goals[RING_INDEX].Count;
        var awards = new List<int>();
        if (rings > EMPTY) awards.Add(FIRST_RING);
        if (Goals[CHEST_INDEX].Count > EMPTY) awards.Add(FIRST_CHEST);
        if (Goals[SHINY_INDEX].Count > EMPTY) awards.Add(FIRST_SHINY);
        if (Goals[TEAM_INDEX].Count > EMPTY) awards.Add(FIRST_UPGRADE);
        if (traded) awards.Add(FIRST_TRADE);
        if (story > WEAPON_MAP || story == WEAPON_MAP && location == EXCAVATION_SITE) awards.Add(WEAPON_RETURN);
        if (rings >= RING_MILESTONE) awards.Add(RING_AWARD);
        if (StoryFinished) awards.Add(STORY_AWARD);
        if (Complete) awards.Add(FULL_AWARD);

        awards.AddRange(ROUTE.Where(step => story >= step.Stage).Select(step => step.Id));
        awards.AddRange(Areas.Where(area => area.Complete).Select(area => area.Id));
        awards.AddRange(Goals.Skip(RING_INDEX).Select((goal, i) => (goal, i))
            .Where(entry => entry.goal.Remaining == EMPTY).Select(entry => RING_COMPLETE + entry.i));
        awards.AddRange(MILESTONES.Where(step => total >= step.Percent).Select(step => step.Id));
        return awards.Order().ToArray();
    }

    internal static LyricProgress?[] Slots(string? folder) =>
        Enumerable.Range(FIRST_SLOT, FILE_COUNT).Select(slot => folder == null ? null : Read(folder, slot)).ToArray();

    internal static int SlotNumber(string name) => Enumerable.Range(FIRST_SLOT, FILE_COUNT)
        .FirstOrDefault(slot => name.Equals(string.Format(FILE_NAME, slot), StringComparison.OrdinalIgnoreCase));

    internal static LyricProgress? Read(string folder, int slot)
    {
        try
        {
            using var stream = File.OpenRead(Path.Combine(folder, string.Format(FILE_NAME, slot)));
            if (stream.Length != LENGTH) return null;

            var bytes = new byte[LENGTH];
            stream.ReadExactly(bytes);
            return Parse(bytes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    internal static LyricProgress? Parse(byte[] data)
    {
        uint Word(int offset) => BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(offset));
        if (data.Length != LENGTH || HEADER.Any(field => Word(field.Offset) != field.Expected)) return null;

        float saved = BinaryPrimitives.ReadSingleBigEndian(data.AsSpan(PERCENT));
        if (!float.IsFinite(saved) || saved < 0 || saved > FULL) return null;

        var fields = new Dictionary<(uint Key, uint Type), int>();
        Array.ForEach(Enumerable.Range(0, (LENGTH - START) / RECORD_SIZE).ToArray(), i =>
        {
            int offset = START + i * RECORD_SIZE;
            var key = (Word(offset), Word(offset + TYPE));
            if (!fields.TryAdd(key, offset)) fields[key] = EMPTY;
        });

        uint? Lookup(uint key, uint type, uint? limit)
        {
            if (fields.TryGetValue((key, type), out int pos) && pos >= START &&
                Word(pos + FLAGS) == 0 && (limit == null || Word(pos + LIMIT) == limit)) return Word(pos + VALUE);

            return null;
        }

        bool valid = true;
        uint Get(uint key, uint type, uint? limit = null)
        {
            if (Lookup(key, type, limit) is { } value) return value;

            valid = false;
            return EMPTY;
        }

        uint Stage(uint type) => (uint)BitOperations.Log2(BitHelper.Mask(Get(MAIN, type, HALF), STAGE_MASK));
        uint first = Stage(FIRST), second = Stage(SECOND);
        uint story = second > 0 ? HALF + second : first;
        uint glyphs = (uint)BitOperations.PopCount(BitHelper.Mask(Get(GLYPHS, GLYPH_TYPE, GLYPH_GOAL), GLYPH_MASK));
        var tiers = Enumerable.Range(0, TEAM).Select(i => Get(TIER_START + (uint)i, VALUE_TYPE)).ToArray();
        if (tiers.Any(tier => tier > TIER_MAX)) return null;

        Goal[] goals =
        [
            new(STORY, story, TOTAL_STAGES, MAIN_WEIGHT),
            new(RING_LABEL, Get(RINGS, VALUE_TYPE), RING_GOAL, OTHER_WEIGHT),
            new(CHEST_LABEL, Get(CHESTS, COUNTER, CHEST_GOAL), CHEST_GOAL, OTHER_WEIGHT),
            new(SHINY_LABEL, Get(SHINIES, COUNTER, SHINY_GOAL), SHINY_GOAL, OTHER_WEIGHT),
            new(CROWN_LABEL, Get(CROWNS, COUNTER, CROWN_GOAL), CROWN_GOAL, OTHER_WEIGHT),
            new(GLYPH_LABEL, glyphs, GLYPH_GOAL, OTHER_WEIGHT),
            new(TEAM_LABEL, (uint)tiers.Sum(tier => (int)tier), UPGRADES, OTHER_WEIGHT)
        ];
        if (!valid) return null;

        return new(saved * PERCENT_SCALE, goals, Lookup, Word(LOCATION));
    }

    private static Area? _Area(Region region, Goal[] goals, Func<uint, uint, uint?, uint?> lookup)
    {
        const uint globalCounter = 1;
        Goal? ReadCounter(uint key, int index, uint target)
        {
            var count = lookup(key - globalCounter + region.Code, COUNTER, target);
            if (count == null || count > target || count > goals[index].Count) return null;

            return new(goals[index].Name, count.Value, target, EMPTY);
        }

        if (ReadCounter(CROWNS, CROWN_INDEX, region.Crowns) is not { } crowns ||
            ReadCounter(SHINIES, SHINY_INDEX, region.Shinies) is not { } shinies ||
            ReadCounter(CHESTS, CHEST_INDEX, region.Chests) is not { } chests) return null;

        return new(region.Id, crowns, shinies, chests);
    }
}
