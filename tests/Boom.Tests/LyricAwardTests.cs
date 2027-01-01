using System.Buffers.Binary;
using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class LyricAwardTests
{
    private const int HEADER = 88, STRIDE = 24, TYPE = 4, VALUE = 12, LIMIT = 20, LOCATION = 68;
    private const int BEGIN = 0, STEP = 1, HALF = 24, FULL = 48, FIELDS = 11;
    private const int PREVIOUS = 0, NEXT = 1, RINGS = 2, CHESTS = 3, CROWNS = 4, SHINIES = 5, UPGRADE = 7;
    private const uint COUNTER = 0x1200000, CROWN = 0x10f02000, SHINY = 0x10f03000, CHEST = 0x10f04000;
    private const uint EXCAVATION = 1, WEAPON = 5, MAX_RINGS = 25000, ALMOST = 24999;
    private const int FIRST_RING = 1, FIRST_CHEST = 8, FIRST_UPGRADE = 15, RETURN = 20, STORY = 54, COMPLETE = 55;
    private const int FIRST_SHINY = 14, FIRST_TRADE = 16;
    private const int TOMB = 32, LAIR = 43, REGION_COUNT = 12, MASTER = 56, FIRST_GLOBAL = 44;
    private const int RING_MILESTONE = 1000, QUARTER = 51, MIDDLE = 52, THREE_QUARTERS = 53;
    private static readonly (int Story, int Award)[] ROUTE =
    [
        (1, 17), (8, 18), (11, 11), (12, 19), (19, 21), (22, 22), (27, 23), (32, 24),
        (35, 25), (36, 26), (41, 27), (43, 28), (45, 29), (46, 30), (48, 31), (48, STORY)
    ];
    private static readonly (uint Code, uint Crowns, uint Shinies, uint Chests)[] REGIONS =
    [
        (0x10, 15, 2, 15), (0x11, 16, 4, 17), (0x12, 12, 4, 9), (0x13, 22, 3, 19),
        (0x14, 13, 5, 13), (0x15, 17, 5, 12), (0x16, 21, 6, 20), (0x18, 12, 5, 9), (0x19, 16, 4, 8),
        (0xf0, 27, 10, 20), (0xf1, 19, 15, 22), (0xf2, 8, 5, 12)
    ];

    internal static void Run()
    {
        _FirstSteps();
        _Quests();
        _Route();
        _Regions();
        _Milestones();
    }

    private static int _Offset(int field) => HEADER + field * STRIDE;
    private static void _Write(byte[] data, int offset, uint value) => BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(offset), value);
    private static void _Set(byte[] data, int field, uint count) => _Write(data, _Offset(field) + VALUE, count);
    private static LyricProgress _Read(byte[] data) => LyricProgress.Parse(data)!;

    private static void _Record(byte[] data, int field, uint key, uint type, uint limit)
    {
        int offset = _Offset(field);
        _Write(data, offset, key);
        _Write(data, offset + TYPE, type);
        _Write(data, offset + VALUE, limit);
        _Write(data, offset + LIMIT, limit);
    }

    private static byte[] _Slot(int story = BEGIN)
    {
        var data = ProgressTests.Sample();
        Array.ForEach(Enumerable.Range(BEGIN, FIELDS).ToArray(), field => _Set(data, field, BEGIN));
        if (story > BEGIN) _Set(data, PREVIOUS, BitHelper.Flag(Math.Min(story, HALF)));
        if (story > HALF) _Set(data, NEXT, BitHelper.Flag(story - HALF));

        return data;
    }

    private static void _FirstSteps()
    {
        var data = _Slot();
        Equal(BEGIN, _Read(data).Earned.Count);
        _Set(data, RINGS, STEP);
        _Set(data, CHESTS, STEP);
        _Set(data, UPGRADE, STEP);
        Equal(true, _Read(data).Earned.SequenceEqual([FIRST_RING, FIRST_CHEST, FIRST_UPGRADE]));
        _Set(data, RINGS, RING_MILESTONE - STEP);
        Equal(false, _Read(data).Earned.Contains(FIRST_GLOBAL));
        _Set(data, RINGS, RING_MILESTONE);
        Equal(true, _Read(data).Earned.Contains(FIRST_GLOBAL));
    }

    private static void _Quests()
    {
        const int trade = FIELDS, chef = trade + STEP, town = chef + STEP;
        const uint converted = 0x20f03000, tradeType = 0x00400001, quest = 0x200200f0, done = 0x02300004;
        const uint improvements = 0x100210f1, repairs = 7;
        var data = _Slot();
        _Set(data, SHINIES, STEP);
        var before = _Read(data);
        Equal(true, before.Earned.SequenceEqual([FIRST_SHINY]));
        Equal(false, before.ChefComplete);
        Equal(false, before.TownRepaired);
        _Record(data, trade, converted, tradeType, STEP);
        _Record(data, chef, quest, done, STEP);
        _Record(data, town, improvements, COUNTER, repairs);
        var after = _Read(data);
        Equal(true, after.Earned.SequenceEqual([FIRST_SHINY, FIRST_TRADE]));
        Equal(true, after.ChefComplete);
        Equal(true, after.TownRepaired);
        _Set(data, trade, STEP + STEP);
        _Set(data, chef, BEGIN);
        _Set(data, town, repairs - STEP);
        var partial = _Read(data);
        Equal(false, partial.Earned.Contains(FIRST_TRADE));
        Equal(false, partial.ChefComplete);
        Equal(false, partial.TownRepaired);
    }

    private static void _Route()
    {
        const int map = 13;
        Array.ForEach(ROUTE, award =>
        {
            Equal(false, _Read(_Slot(award.Story - STEP)).Earned.Contains(award.Award), award);
            Equal(true, _Read(_Slot(award.Story)).Earned.Contains(award.Award), award);
        });
        var data = _Slot(map);
        _Write(data, LOCATION, WEAPON);
        Equal(false, _Read(data).Earned.Contains(RETURN));
        _Write(data, LOCATION, EXCAVATION);
        Equal(true, _Read(data).Earned.Contains(RETURN));
        Equal(true, _Read(_Slot(map + STEP)).Earned.Contains(RETURN));
    }

    private static void _Regions()
    {
        const int first = FIELDS, last = LAIR - TOMB;
        const uint missing = 14, all = 15;
        var data = ProgressTests.Sample();
        Equal(BEGIN, _Read(data).Areas.Count);
        var field = first;
        void Add(uint key, uint limit) => _Record(data, field++, key, COUNTER, limit);

        Array.ForEach(REGIONS, region =>
        {
            Add(CROWN + region.Code, region.Crowns);
            Add(SHINY + region.Code, region.Shinies);
            Add(CHEST + region.Code, region.Chests);
        });
        var parsed = _Read(data);
        Equal(REGION_COUNT, parsed.Areas.Count);
        Equal(LAIR, parsed.Areas[last].Id);
        Equal(true, Enumerable.Range(TOMB, MASTER - TOMB).SequenceEqual(parsed.Earned.Where(id => id >= TOMB)));
        Equal(true, parsed.Complete);
        _Set(data, first, missing);
        var partial = _Read(data);
        Equal(false, partial.Earned.Contains(TOMB));
        Equal((uint)STEP, partial.Areas[BEGIN].Crowns.Remaining);
        Equal(true, partial.Earned.Contains(LAIR));
        _Set(data, first, all + STEP);
        Equal(REGION_COUNT - STEP, _Read(data).Areas.Count);
        _Set(data, first, all);
        _Write(data, _Offset(first) + LIMIT, missing);
        Equal(false, _Read(data).Earned.Contains(TOMB));
        _Write(data, _Offset(first) + LIMIT, all);
        data.AsSpan(_Offset(first), STRIDE).CopyTo(data.AsSpan(_Offset(field)));
        Equal(false, _Read(data).Earned.Contains(TOMB));
        Equal(true, _Read(data).Earned.Contains(COMPLETE));
    }

    private static void _Milestones()
    {
        const int partial = 18, late = 42;
        const int chests = 176, crowns = 198, shinies = 68;
        void Threshold(byte[] data, int award, decimal percent)
        {
            _Set(data, RINGS, ALMOST);
            var before = _Read(data);
            Equal(percent, before.AccuratePercentage);
            Equal(false, before.Earned.Contains(award));
            _Set(data, RINGS, MAX_RINGS);
            Equal(true, _Read(data).Earned.Contains(award));
        }

        const decimal quarter = 25m, half = 50m, majority = 75m;
        Threshold(_Slot(partial), QUARTER, quarter);
        Threshold(_Slot(FULL), MIDDLE, half);
        var data = _Slot(late);
        _Set(data, CHESTS, chests);
        _Set(data, CROWNS, crowns);
        _Set(data, SHINIES, shinies);
        Threshold(data, THREE_QUARTERS, majority);
        Equal(false, _Read(ProgressTests.Sample(ALMOST)).Earned.Contains(COMPLETE));
    }
}
