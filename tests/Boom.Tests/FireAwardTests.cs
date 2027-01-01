using System.Buffers.Binary;
using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class FireAwardTests
{
    private const int FIRST = 0, SECOND = 1, THIRD = 2, EMPTY = 0, SET = 1, STEP = 1;
    private const int SIZE = 0x17F0, HEADER = 8, LENGTH = HEADER + SIZE * 3, CREATED = 0x17EC;
    private const int PERCENT = 0x18, RAGNIUM = 0x28, CASE = 0x17B8, WORKSHOP = 0x17C0;
    private const int LEVELS = 0x54, STRIDE = 80, CARDS = 12, TARGET = 16, HAMMER = 20, JUNK = 24, RINGS = 28;
    private const int UNLOCK = 72, CLEARED = 75, PERFECT = 78, RECORDS = 74, STAGES = 20, MAIN_SLOT = 8;
    private const int HOVERCRAFT = 44, SUB_THREE = 52, TUBE = 56, RIVAL = 68, DOUBLE = 2;
    private const int FIRST_HAMMER = 6, FIRST_JUNK = 7, FIRST_CARD = 8, FIRST_RAGNIUM = 9, ROOM = 10;
    private const int UPGRADES = 11, WORD_SIZE = sizeof(uint), MASTERED = 65, FULL = 94, RING_AWARD = 99, FINAL_HAMMER = 100;
    private const int ALL_CARDS = 89, NODES = 92, FIRST_RIVAL = 59, ALL_MAIN = 85, PARTS = 3, RING_GOAL = 200;
    private const uint FINAL_BIT = 0x40, SAMPLE_UPGRADE = 0xA2ADB480;
    private const string PARTIAL = "Hammer 3/3   Junk 0/3   Card 1/1";
    private static readonly uint[] IDS =
    [
        0x0796649D, 0x3C7C9FDE, 0x7162DB1F, 0xA6491660, 0x5DE843CD, 0x92CE7F0E, 0xC7B4BA4F, 0xFC9AF590,
        0xFF01B62A, 0x33E7F16B, 0x68CE2CAC, 0x9DB467ED, 0x8B5B53BC, 0xC0418EFD, 0xF527CA3E, 0x2A0E057F,
        0xA1727E5D, 0xD658B99E, 0x0B3EF4DF, 0x40253020,
        0xD3E05789, 0x9DBD79D6, 0x7A25FAE8, 0xA60AB8AE,
        0xEAEDC4BB, 0x1FD3FFFC, 0x54BA3B3D, 0x89A0767E, 0xBE86B1BF, 0xF36CED00,
        0x2A7E37C0, 0x5F647301, 0x944AAE42, 0xC930E983, 0xFE1724C4, 0x32FD6005,
        0x291A30DB, 0x5E006C1C, 0x92E6A75D, 0xC7CCE29E, 0xFCB31DDF, 0x31995920,
        0xAFF7231B, 0xE4DD5E5C, 0x19C3999D, 0x4EA9D4DE, 0x8390101F, 0xB8764B60,
        0xED5C86A1, 0x2242C1E2, 0x5728FD23, 0xE2F214B9, 0x17D84FFA, 0x4CBE8B3B
    ];
    private static readonly int[] ROUTE =
    [
        23, 24, 25, 26, 27, 28, 29, 30, 11, 12, 13, 14, 19, 20, 21, 22, 15, 16, 17, 18,
        33, 31, 32, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 47, 48, 49, 50,
        51, 52, 53, 54, 55, 56, 57, 58, 59, 60, 61, 62, 63, 64
    ];

    internal static void Run()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            _Invalid(folder.FullName);
            _Stages(folder.FullName);
            _Collections(folder.FullName);
            _Milestones(folder.FullName);
        }
        finally { folder.Delete(true); }
    }

    private static int _Start(int slot) => HEADER + SIZE * slot;
    private static int _Offset(int slot, int index) => _Start(slot) + LEVELS + STRIDE * index;
    private static void _Word(byte[] data, int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), value);

    private static void _Create(byte[] data, int slot)
    {
        data[_Start(slot) + CREATED] = SET;
        data[_Start(slot) + CASE] = SET;
        var keys = IDS.Take(STAGES).Concat(IDS.Take(STAGES).Select(key => key + STEP)).Concat(IDS.Skip(STAGES)).ToArray();
        Array.ForEach(Enumerable.Range(FIRST, RECORDS).ToArray(), index =>
        {
            int offset = _Offset(slot, index);
            _Word(data, offset, keys[index]);
            data[offset + TARGET] = index switch
            {
                >= STAGES and < STAGES + STAGES => SET,
                >= HOVERCRAFT and < SUB_THREE => SET,
                >= SUB_THREE and < TUBE => DOUBLE,
                _ => EMPTY
            };
        });
    }

    private static FireAwards _Read(string folder, byte[] data)
    {
        _Word(data, FIRST, CrystalProgress.Checksum(data));
        File.WriteAllBytes(Path.Combine(folder, FireProgress.FILE_NAME), data);
        return FireProgress.Awards(folder);
    }

    private static void _Invalid(string folder)
    {
        Equal(true, FireProgress.ReadAwards(null) == null);
        Equal(true, FireProgress.ReadAwards(folder) == null);
        Equal(FINAL_HAMMER, FireProgress.Awards(null).Details.Length);
        var data = new byte[LENGTH];
        _Create(data, FIRST);
        data[_Offset(FIRST, FIRST) + CLEARED] = SET;
        data[_Start(FIRST) + CREATED] = EMPTY;
        Equal(EMPTY, _Read(folder, data).Earned.Length);
        data[_Start(FIRST) + CREATED] = SET;
        File.WriteAllBytes(Path.Combine(folder, FireProgress.FILE_NAME), data);
        Equal(true, FireProgress.ReadAwards(folder) == null);
        _Word(data, _Offset(FIRST, MAIN_SLOT), IDS[FIRST]);
        Equal(EMPTY, _Read(folder, data).Earned.Length);
        _Create(data, FIRST);
        data[_Offset(FIRST, MAIN_SLOT) + HAMMER] = PARTS + STEP;
        Equal(EMPTY, _Read(folder, data).Earned.Length);
    }

    private static void _Stages(string folder)
    {
        var data = new byte[LENGTH];
        _Create(data, SECOND);
        Equal(EMPTY, _Read(folder, data).Earned.Length);
        Array.ForEach(Enumerable.Range(FIRST, ROUTE.Length).ToArray(), index =>
        {
            int row = index < STAGES ? index : index + STAGES;
            int offset = _Offset(SECOND, row);
            int flag = ROUTE[index] >= FIRST_RIVAL ? UNLOCK : CLEARED;
            data[offset + flag] = SET;
            Equal(true, _Read(folder, data).Earned.SequenceEqual([ROUTE[index]]), index);
            data[offset + flag] = EMPTY;
        });
        data[_Offset(SECOND, RIVAL) + CLEARED] = SET;
        Equal(EMPTY, _Read(folder, data).Earned.Length);
    }

    private static void _Collections(string folder)
    {
        var data = new byte[LENGTH];
        _Create(data, FIRST);
        _Create(data, THIRD);
        int stage = _Offset(THIRD, MAIN_SLOT), room = _Offset(THIRD, MAIN_SLOT + STAGES);
        data[_Offset(FIRST, MAIN_SLOT) + JUNK] = PARTS;
        data[stage + HAMMER] = PARTS;
        data[room + CARDS] = SET;
        var split = _Read(folder, data);
        Equal(true, split.Earned.SequenceEqual([FIRST_HAMMER, FIRST_JUNK, FIRST_CARD]));
        Equal(PARTIAL, split.Details[MASTERED - STEP]);
        data[stage + JUNK] = PARTS;
        data[room + CLEARED] = SET;
        _Word(data, _Start(THIRD) + RAGNIUM, SET);
        var same = _Read(folder, data);
        Equal(true, same.Earned.SequenceEqual([FIRST_HAMMER, FIRST_JUNK, FIRST_CARD, FIRST_RAGNIUM, ROOM, MASTERED]));
    }

    private static void _Milestones(string folder)
    {
        var data = new byte[LENGTH];
        _Create(data, THIRD);
        int start = _Start(THIRD);
        Array.ForEach(Enumerable.Range(FIRST, RECORDS).ToArray(), index =>
        {
            int offset = _Offset(THIRD, index);
            data[offset + (index >= RIVAL ? UNLOCK : CLEARED)] = SET;
            data[offset + PERFECT] = SET;
            data[offset + CARDS] = data[offset + TARGET];
            if (index >= STAGES) return;

            data[offset + HAMMER] = PARTS;
            data[offset + JUNK] = PARTS;
        });
        Array.ForEach(Enumerable.Range(FIRST, UPGRADES).ToArray(),
            index => _Word(data, start + WORKSHOP + index * WORD_SIZE, SAMPLE_UPGRADE + (uint)index));
        int missing = _Offset(THIRD, SUB_THREE) + CARDS;
        data[missing] = SET;
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(start + PERCENT), MathF.BitDecrement(SET));
        int rings = _Offset(THIRD, TUBE) + RINGS;
        data[rings] = RING_GOAL - STEP;
        var partial = _Read(folder, data);
        Equal(true, partial.Earned.Contains(ALL_MAIN));
        Equal(true, partial.Earned.Contains(NODES));
        Equal(false, partial.Earned.Intersect([ALL_CARDS, FULL, RING_AWARD, FINAL_HAMMER]).Any());
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(start + PERCENT), SET);
        Equal(false, _Read(folder, data).Earned.Contains(FULL));
        data[missing] = DOUBLE;
        data[rings] = RING_GOAL;
        _Word(data, start + CASE, FINAL_BIT);
        var all = _Read(folder, data);
        Equal(true, all.Earned.SequenceEqual(Enumerable.Range(FIRST_HAMMER, FULL - FIRST_HAMMER + STEP).Append(RING_AWARD).Append(FINAL_HAMMER)));
    }
}
