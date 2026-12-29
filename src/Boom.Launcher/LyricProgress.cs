using System.Buffers.Binary;
using System.Numerics;

namespace Boom.Launcher;

internal sealed class LyricProgress(float percentage, LyricProgress.Goal[] goals)
{
    internal bool StoryFinished => Goals[STORY_INDEX].Remaining == EMPTY;
    internal bool Complete => AccuratePercentage == PERCENT_SCALE;
    internal float Percentage => percentage;
    internal decimal AccuratePercentage { get; } = _Calculate(goals);

    private static decimal _Calculate(Goal[] goals)
    {
        const decimal highestIncomplete = 99.99m;
        const int digits = 2;
        if (goals.All(goal => goal.Remaining == EMPTY)) return PERCENT_SCALE;

        var total = goals.Sum(goal => goal.Weight * (decimal)(goal.Target - goal.Remaining) / goal.Target);
        return Math.Min(highestIncomplete, Math.Round(total, digits, MidpointRounding.AwayFromZero));
    }

    internal Goal[] Goals => goals;
    internal readonly record struct Goal(string Name, uint Count, uint Target, int Weight)
    {
        internal uint Remaining => Target - Math.Min(Count, Target);
    }

    internal const string OPTION = "--completion-setting";
    internal const string SETTING = "accurate-completion";
    private const int EMPTY = 0, FULL = 1, STORY_INDEX = 0, FIRST_SLOT = 1;
    internal const int FILE_COUNT = 3;
    private const string FILE_NAME = "game_{0:00}.sav";
    private const int LENGTH = 29252, START = 88, RECORD_SIZE = 24, TAG = 0x20627262, PERCENT = 72;
    private const int TYPE = 4, FLAGS = 8, VALUE = 12, LIMIT = 20, PERCENT_SCALE = 100;
    private const int MAIN_WEIGHT = 40, OTHER_WEIGHT = 10;
    private const uint MAIN = 0x10005001, FIRST = 0x17300000, SECOND = 0x18300000, HALF = 24;
    private const uint STAGE_MASK = 0x1fffffe, GLYPH_MASK = 0x3fe, TOTAL_STAGES = 48;
    private const uint COUNTER = 0x01200000, VALUE_TYPE = 0x200000, GLYPH_TYPE = 0x01300000;
    private const uint RINGS = 0x10f00001, CHESTS = 0x10f04001, SHINIES = 0x10f03001, CROWNS = 0x10f02001;
    private const uint GLYPHS = 0x10f81001, TIER_START = 0x10f80fe7;
    private const uint RING_GOAL = 25000, CHEST_GOAL = 176, SHINY_GOAL = 68, CROWN_GOAL = 198, GLYPH_GOAL = 9;
    private const int TEAM = 4, TIER_MAX = 4, UPGRADES = TEAM * TIER_MAX;
    private const string STORY = "Story progress", RING_LABEL = "Total Rings Collected", CHEST_LABEL = "Robot Scrap Chests";
    private const string SHINY_LABEL = "Shinies", CROWN_LABEL = "Crowns (excl. Shinies)", GLYPH_LABEL = "Power Glyphs", TEAM_LABEL = "Team Upgrades";
    private static readonly (int Offset, uint Expected)[] HEADER =
    [
        (4, LENGTH), (8, 12), (12, TAG), (16, 40), (56, TAG), (60, 16), (76, TAG),
        (80, RECORD_SIZE), (84, LENGTH - START - sizeof(uint)), (LENGTH - sizeof(uint), TAG)
    ];

    internal static LyricProgress?[] Slots(string? folder) =>
        Enumerable.Range(FIRST_SLOT, FILE_COUNT).Select(slot => folder == null ? null : Read(folder, slot)).ToArray();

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

        bool valid = true;
        uint Get(uint key, uint type, uint? limit = null)
        {
            if (fields.TryGetValue((key, type), out int pos) && pos >= START &&
                Word(pos + FLAGS) == 0 && (limit == null || Word(pos + LIMIT) == limit)) return Word(pos + VALUE);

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
        return valid ? new(saved * PERCENT_SCALE, goals) : null;
    }
}
