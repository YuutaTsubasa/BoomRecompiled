using System.Buffers.Binary;
using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class CrystalAwardTests
{
    private const int FIRST = 0, SECOND = 1, THIRD = 2, SET = 1, STEP = 1, SIZE = 5248, HEADER = 8, STRIDE = 284;
    private const int LENGTH = HEADER + SIZE * 3, CREATED = 0x1478, LEVEL = 0x120, CLEAR = 0x16D, GOLD = 0x170;
    private const int SHARDS = 0x12C, PIECES = 0x130, BEST_RINGS = 0x134, TIME = 0x138;
    private const int RESTORED = 0x48, GIVEN = 0x20, TOYS = 0x1458, LAST_TOYS = 0x145C, ASSEMBLED = 0x1460;
    private const int BEACH = 0, STICKS = 2, SHADOW = 5, TUBE = 12;
    private const int PIECE = 8, SHARD = 9, TOY = 10, FIRST_MASTER = 29, ALL_MASTERS = 37;
    private const int BUILT = 38, CRYSTAL = 39, RACES = 40, TUBES = 41, BADGES = 42, COLLECTION = 43, ALL_GOLD = 44;
    private const int COUNT = 50, SHARD_GOAL = 5, PIECE_GOAL = 6, CRYSTAL_GOAL = 40, TUBE_RINGS = 250;
    private const uint FULL_TOYS = 0x1FFFFFFF, WITHOUT_BONUS = 0x0FFFFFFF;
    private const string DETAIL = "Blueprint pieces 6/6   Shards 0/5";
    private static readonly (uint Key, int Award, int Mastery)[] RECORDS =
    [
        (0x1CCD2A84, 11, 29), (0x20AEBF7E, 12, 30), (0x20AEBF7F, 14, 0), (0xF3A09CE0, 15, 31),
        (0x28890A49, 17, 32), (0x28890A4A, 18, 0), (0x7680E8AC, 20, 33), (0x3CE747E4, 22, 34),
        (0x3CE747E5, 23, 0), (0x6DD3F66B, 24, 35), (0xBEBFB19F, 26, 36), (0x50DE9E80, 28, 0),
        (0x9423EB85, 13, 0), (0x9423EB86, 16, 0), (0x9423EB87, 19, 0), (0x9423EB88, 21, 0),
        (0x9423EB89, 25, 0), (0x9423EB8A, 27, 0)
    ];

    internal static void Run()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            _Invalid(temp.FullName);
            _Stages(temp.FullName);
            _SeparateSlots(temp.FullName);
            _FullProgress(temp.FullName);
            _Races(temp.FullName);
        }
        finally { temp.Delete(true); }
    }

    private static int _Start(int slot) => HEADER + slot * SIZE;
    private static int _Offset(int slot, int index) => _Start(slot) + index * STRIDE;
    private static void _Word(byte[] data, int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), value);

    private static void _Create(byte[] data, int slot)
    {
        data[_Start(slot) + CREATED] = SET;
        Array.ForEach(Enumerable.Range(FIRST, RECORDS.Length).ToArray(),
            index => _Word(data, _Offset(slot, index) + LEVEL, RECORDS[index].Key));
    }

    private static CrystalAwards _Read(string folder, byte[] data)
    {
        _Word(data, FIRST, CrystalProgress.Checksum(data));
        File.WriteAllBytes(Path.Combine(folder, CrystalProgress.FILE_NAME), data);
        return CrystalProgress.Awards(folder);
    }

    private static void _Invalid(string folder)
    {
        var empty = CrystalProgress.Awards(null);
        Equal(COUNT, empty.Details.Length);
        Equal(true, empty.Details.All(detail => detail == string.Empty));
        Equal(FIRST, CrystalProgress.Awards(folder).Earned.Length);
        var data = new byte[LENGTH];
        _Create(data, SECOND);
        int offset = _Offset(SECOND, BEACH);
        data[offset + CLEAR] = SET;
        _Word(data, offset + LEVEL, RECORDS[SHADOW].Key);
        Equal(FIRST, _Read(folder, data).Earned.Length);
        _Create(data, SECOND);
        data[_Start(SECOND) + CREATED] = FIRST;
        Equal(FIRST, _Read(folder, data).Earned.Length);
        data[_Start(SECOND) + CREATED] = SET;
        File.WriteAllBytes(Path.Combine(folder, CrystalProgress.FILE_NAME), data);
        Equal(FIRST, CrystalProgress.Awards(folder).Earned.Length);
        _Word(data, offset + PIECES, PIECE_GOAL + STEP);
        Equal(FIRST, _Read(folder, data).Earned.Length);
    }

    private static void _Stages(string folder)
    {
        Array.ForEach(Enumerable.Range(FIRST, RECORDS.Length).ToArray(), index =>
        {
            var data = new byte[LENGTH];
            _Create(data, FIRST);
            int offset = _Offset(FIRST, index);
            var record = RECORDS[index];
            data[offset + CLEAR] = SET;
            var progress = _Read(folder, data);
            Equal(true, progress.Earned.SequenceEqual([record.Award]), record);
            Equal(index == BEACH, progress.BeachCleared[FIRST]);
            if (record.Mastery == FIRST) return;

            _Word(data, offset + SHARDS, SHARD_GOAL);
            _Word(data, offset + PIECES, PIECE_GOAL);
            Equal(true, _Read(folder, data).Earned.SequenceEqual([PIECE, SHARD, record.Award, record.Mastery]), record);
        });
    }

    private static void _SeparateSlots(string folder)
    {
        var data = new byte[LENGTH];
        _Create(data, FIRST);
        _Create(data, THIRD);
        _Word(data, _Offset(FIRST, BEACH) + SHARDS, SHARD_GOAL);
        _Word(data, _Offset(THIRD, BEACH) + PIECES, PIECE_GOAL);
        var progress = _Read(folder, data);
        Equal(true, progress.Earned.SequenceEqual([PIECE, SHARD]));
        Equal(DETAIL, progress.Details[FIRST_MASTER - STEP]);
        _Word(data, _Start(THIRD) + TOYS, SET);
        Equal(true, _Read(folder, data).Earned.Contains(TOY));
    }

    private static void _FullProgress(string folder)
    {
        var data = new byte[LENGTH];
        _Create(data, THIRD);
        int start = _Start(THIRD);
        Array.ForEach(Enumerable.Range(FIRST, RECORDS.Length).ToArray(), index =>
        {
            int offset = _Offset(THIRD, index);
            data[offset + CLEAR] = SET;
            data[offset + GOLD] = SET;
            _Word(data, offset + BEST_RINGS, TUBE_RINGS);
            if (RECORDS[index].Mastery == FIRST) return;

            _Word(data, offset + SHARDS, SHARD_GOAL);
            _Word(data, offset + PIECES, PIECE_GOAL);
        });
        _Word(data, start + TOYS, uint.MaxValue);
        _Word(data, start + LAST_TOYS, WITHOUT_BONUS);
        _Word(data, start + GIVEN, CRYSTAL_GOAL - STEP);
        _Word(data, _Offset(THIRD, TUBE) + BEST_RINGS, TUBE_RINGS - STEP);
        data[_Offset(THIRD, SHADOW) + GOLD] = FIRST;
        var partial = _Read(folder, data).Earned;
        Equal(true, partial.Contains(ALL_MASTERS));
        Equal(true, partial.Contains(BADGES));
        int[] missing = [BUILT, CRYSTAL, RACES, TUBES, COLLECTION, ALL_GOLD];
        Equal(false, partial.Intersect(missing).Any());
        data[start + ASSEMBLED] = byte.MaxValue;
        data[start + RESTORED] = SET;
        data[_Offset(THIRD, SHADOW) + GOLD] = SET;
        _Word(data, start + GIVEN, CRYSTAL_GOAL);
        _Word(data, start + LAST_TOYS, FULL_TOYS);
        _Word(data, _Offset(THIRD, TUBE) + BEST_RINGS, TUBE_RINGS);
        var full = _Read(folder, data);
        Equal(true, full.Earned.SequenceEqual(Enumerable.Range(PIECE, ALL_GOLD - PIECE + STEP)));
        Equal(true, full.BeachCleared.SequenceEqual([false, false, true]));
    }

    private static void _Races(string folder)
    {
        const float initial = 120.5f, best = 120.4f;
        var data = new byte[LENGTH];
        _Create(data, FIRST);
        _Create(data, SECOND);
        void Set(int slot, int index, float seconds)
        {
            int offset = _Offset(slot, index);
            data[offset + CLEAR] = SET;
            BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(offset + TIME), seconds);
        }

        Set(FIRST, STICKS, initial);
        var before = _Read(folder, data);
        Set(SECOND, STICKS, best);
        Set(FIRST, SHADOW, best);
        Equal(false, _Read(folder, data).Improved(before));
        Set(FIRST, STICKS, float.NaN);
        Equal(false, _Read(folder, data).Improved(before));
        Set(FIRST, STICKS, best);
        var after = _Read(folder, data);
        Equal(true, after.Improved(before));
        Equal(false, before.Improved(after));
    }
}
