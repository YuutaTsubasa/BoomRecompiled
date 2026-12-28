using System.Buffers.Binary;
using Boom.Launcher;
using Boom.Formats.Ctr;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class CrystalProgressTests
{
    private const string FILE_NAME = "game_save.dat";
    private const int CHECKSUM_SIZE = sizeof(uint), HEADER = 8, SLOT_SIZE = 5248, SLOTS = 3, CREATED = 0x1478;
    private const int FIRST = 0, SECOND = 1, THIRD = 2, MISSING = -1, EMPTY = 0, SET = 1, INVALID = 2;
    private const int LENGTH = HEADER + SLOT_SIZE * SLOTS, STRIDE = 284, LEVEL_ID = 0x120, CLEARED = 0x16D;
    private const uint STICKS = 0x20AEBF7F, METAL = 0x3CE747E5, LYRIC = 0x50DE9E80, BLANK_CRC = 0x784F5F9D;
    private const int LINK_ONLY = 0, STICKS_TIER = 1, METAL_TIER = 2, LYRIC_TIER = 3;
    private static readonly uint[] IDS = [STICKS, METAL, LYRIC];
    private static readonly int[] SLOTS_TO_TEST = [FIRST, SECOND, THIRD];

    internal static void ReadProgress()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            _ReadSlots(temp.FullName);
            _RejectInvalid(temp.FullName);
            _CheckRecordOrder(temp.FullName);
            _CheckLink(temp.FullName);
        }
        finally { temp.Delete(true); }
    }

    private static int _Start(int slot) => HEADER + slot * SLOT_SIZE;

    private static byte[] _Empty()
    {
        var data = new byte[LENGTH];
        data[CHECKSUM_SIZE] = SET;
        Array.ForEach(SLOTS_TO_TEST, slot => Array.ForEach(SLOTS_TO_TEST, index =>
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(_Start(slot) + LEVEL_ID + index * STRIDE), IDS[index])));
        Equal(BLANK_CRC, CrystalProgress.Checksum(data));
        return data;
    }

    private static void _Store(string folder, byte[] data)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(data, CrystalProgress.Checksum(data));
        File.WriteAllBytes(Path.Combine(folder, FILE_NAME), data);
    }

    private static void _ReadSlots(string folder)
    {
        Equal<int?>(null, CrystalProgress.Read(folder));
        var data = _Empty();
        _Store(folder, data);
        Equal<int?>(null, CrystalProgress.Read(folder));
        data[_Start(FIRST) + CREATED] = SET;
        _Store(folder, data);
        Equal<int?>(LINK_ONLY, CrystalProgress.Read(folder));
        Equal<int?>(null, CrystalProgress.Read(folder, SECOND));
        Equal<int?>(null, CrystalProgress.Read(folder, MISSING));
        Equal<int?>(null, CrystalProgress.Read(folder, SLOTS));

        Array.ForEach(SLOTS_TO_TEST, slot =>
        {
            data[_Start(slot) + CREATED] = SET;
            data[_Start(slot) + CLEARED + slot * STRIDE] = SET;
        });
        _Store(folder, data);
        Equal<int?>(STICKS_TIER, CrystalProgress.Read(folder, FIRST));
        Equal<int?>(METAL_TIER, CrystalProgress.Read(folder, SECOND));
        Equal<int?>(LYRIC_TIER, CrystalProgress.Read(folder, THIRD));
        Equal<int?>(LYRIC_TIER, CrystalProgress.Read(folder));

        data[_Start(THIRD) + CREATED] = EMPTY;
        _Store(folder, data);
        Equal<int?>(METAL_TIER, CrystalProgress.Read(folder));
        Equal(true, File.ReadAllBytes(Path.Combine(folder, FILE_NAME)).SequenceEqual(data));
    }

    private static void _CheckRecordOrder(string folder)
    {
        const int sticksId = 0x360, metalId = 0xA08, lyricId = 0xD5C;
        const int sticksClear = 0x3AD, metalClear = 0xA55, lyricClear = 0xDA9;
        var data = new byte[LENGTH];
        data[CHECKSUM_SIZE] = SET;
        data[_Start(FIRST) + CREATED] = SET;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(sticksId), STICKS);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(metalId), METAL);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(lyricId), LYRIC);
        data[sticksClear] = SET;
        _Store(folder, data);
        Equal<int?>(STICKS_TIER, CrystalProgress.Read(folder, FIRST));
        data[metalClear] = SET;
        _Store(folder, data);
        Equal<int?>(METAL_TIER, CrystalProgress.Read(folder, FIRST));
        data[lyricClear] = SET;
        _Store(folder, data);
        Equal<int?>(LYRIC_TIER, CrystalProgress.Read(folder, FIRST));
    }

    private static void _CheckLink(string run)
    {
        const string marker = "wiiu.slot";
        string folder = Directory.CreateDirectory(Path.Combine(run, SaveBackups.FOLDER)).FullName;
        var data = _Empty();
        data[_Start(FIRST) + CREATED] = SET;
        data[_Start(SECOND) + CREATED] = SET;
        data[_Start(SECOND) + CLEARED + THIRD * STRIDE] = SET;
        _Store(folder, data);
        Equal<int?>(LYRIC_TIER, CrystalProgress.Linked(run));
        Equal(true, CrystalSlot.Select(run, FIRST));
        Equal<int?>(LINK_ONLY, CrystalProgress.Linked(run));
        data[_Start(FIRST) + CLEARED] = SET;
        _Store(folder, data);
        Equal<int?>(STICKS_TIER, CrystalProgress.Linked(run));
        Equal(true, CrystalSlot.Select(run, THIRD));
        Equal<int?>(null, CrystalProgress.Linked(run));
        File.WriteAllBytes(Path.Combine(run, marker), []);
        Equal<int?>(null, CrystalProgress.Linked(run));
    }

    private static void _RejectInvalid(string folder)
    {
        string path = Path.Combine(folder, FILE_NAME);
        var data = _Empty();
        File.WriteAllBytes(path, data[..SLOT_SIZE]);
        Equal<int?>(null, CrystalProgress.Read(folder));
        data[_Start(FIRST) + CREATED] = SET;
        _Store(folder, data);
        data[_Start(FIRST) + CLEARED] = SET;
        File.WriteAllBytes(path, data);
        Equal<int?>(null, CrystalProgress.Read(folder));
        data[_Start(FIRST) + CLEARED] = INVALID;
        _Store(folder, data);
        Equal<int?>(null, CrystalProgress.Read(folder));
        data[_Start(FIRST) + CLEARED] = SET;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(_Start(FIRST) + LEVEL_ID), METAL);
        _Store(folder, data);
        Equal<int?>(null, CrystalProgress.Read(folder));
        _Store(folder, new byte[LENGTH]);
        Equal<int?>(null, CrystalProgress.Read(folder));
    }
}
