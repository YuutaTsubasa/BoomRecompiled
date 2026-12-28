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

    private static readonly (int Offset, uint Value)[] FIELDS = [(4, SIZE), (8, 12), (12, TAG), (16, 40), (56, TAG), (60, 16), (76, TAG),
        (80, STRIDE), (84, SIZE - HEADER_LENGTH), (SIZE - sizeof(uint), TAG)];

    internal static void Unlocks()
    {
        const int none = 0, quarter = 25, nearly = 99, earned = 3, full = 100, last = 1;
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var library = new Library(directory.FullName);
            Array.ForEach(Game.All, game =>
            {
                Equal(none, library.RecordProgress(game, null).Best);
                Equal(none, library.RecordProgress(game, quarter - last).Unlocked);
                Equal(earned, library.RecordProgress(game, nearly).Unlocked);
                var reopened = new Library(directory.FullName);
                Equal(none, reopened.RecordProgress(game, nearly).Unlocked);
                Equal(earned * quarter, reopened.RecordProgress(game, quarter).Best);
                Equal(last, reopened.RecordProgress(game, full).Unlocked);
                Equal(full, library.RecordProgress(game, null).Best);
                Equal(none, library.RecordProgress(game, full).Unlocked);
            });
        }
        finally { directory.Delete(true); }
    }

    internal static void Goals()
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
        Field(STORY, NEXT, LAST, HALF);
        int rings = pos;
        Field(RINGS, NUMBER, COLLECTED);
        Field(CHESTS, COUNT, CHEST_GOAL, CHEST_GOAL);
        Field(CROWNS, COUNT, CROWN_GOAL, CROWN_GOAL);
        Field(SHINIES, COUNT, SHINY_GOAL, SHINY_GOAL);
        Field(GLYPHS, BITS, MASK, GLYPH_TARGET);
        Array.ForEach(Enumerable.Range(START, (int)TEAM).ToArray(), n => Field(TIERS + (uint)n, NUMBER, TEAM));

        var parsed = LyricProgress.Parse(data)!;
        Equal(DISPLAY, parsed.Percentage);
        Equal(TOTAL, parsed.Goals[START].Count);
        Equal(LEFT, parsed.Goals[RINGS_INDEX].Remaining);
        Equal(GLYPH_TARGET, parsed.Goals[GLYPH_INDEX].Count);
        Equal(true, parsed.Goals.Where(goal => goal.Remaining > START).Single() == parsed.Goals[RINGS_INDEX]);
        Word(rings + VALUE, EXTRA);
        Equal((uint)START, LyricProgress.Parse(data)!.Goals[RINGS_INDEX].Remaining);
        Equal(null, LyricProgress.Parse(data[..HEADER]));
        BinaryPrimitives.WriteSingleBigEndian(data.AsSpan(PERCENT), float.NaN);
        Equal(null, LyricProgress.Parse(data));
        BinaryPrimitives.WriteSingleBigEndian(data.AsSpan(PERCENT), SCORE);
        Field(RINGS, NUMBER, EXTRA);
        Equal(null, LyricProgress.Parse(data));
    }
}
