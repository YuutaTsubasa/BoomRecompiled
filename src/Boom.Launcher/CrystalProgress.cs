using System.Buffers.Binary;
using Boom.Formats.Ctr;

namespace Boom.Launcher;

internal static class CrystalProgress
{
    private const string FILE_NAME = "game_save.dat";
    private const int CHECKSUM_SIZE = sizeof(uint), HEADER = 8, SLOT_SIZE = 0x1480, SLOTS = 3, FIRST = 0, CREATED = 0x1478;
    private const int LENGTH = HEADER + SLOT_SIZE * SLOTS, EMPTY = 0, SET = 1, NO_WINS = 0;
    private const int UNIQUE_MATCH = 1;
    private const int RECORDS = 18, STRIDE = 0x11C, LEVEL_ID = 0x120, CLEARED = 0x16D;
    private const uint STICKS = 0x20AEBF7F, METAL_SONIC = 0x3CE747E5, LYRIC = 0x50DE9E80;
    private const int STICKS_TIER = 1, METAL_TIER = 2, LYRIC_TIER = 3;
    private const uint CRC_POLYNOMIAL = 0xEDB88320, RADIX = 2;
    private const int BYTE_VALUES = 256, BYTE_BITS = 8;
    private static readonly uint[] TABLE = Enumerable.Range(FIRST, BYTE_VALUES)
        .Select(value => Enumerable.Range(FIRST, BYTE_BITS).Aggregate((uint)value, _CrcBit)).ToArray();

    internal static int? Linked(string run)
    {
        string folder = Path.Combine(run, SaveBackups.FOLDER);
        return CrystalSlot.Selected(run) is { } slot ? Read(folder, slot) : Read(folder);
    }

    internal static int? Read(string folder, int slot) =>
        slot is >= FIRST and < SLOTS && _Open(folder) is { } data ? _Tier(data, slot) : null;

    internal static int? Read(string folder) =>
        _Open(folder) is { } data ? Enumerable.Range(FIRST, SLOTS).Max(slot => _Tier(data, slot)) : null;

    private static byte[]? _Open(string folder)
    {
        try
        {
            using var stream = File.OpenRead(Path.Combine(folder, FILE_NAME));
            if (stream.Length != LENGTH) return null;

            var data = new byte[LENGTH];
            stream.ReadExactly(data);
            return BinaryPrimitives.ReadUInt32LittleEndian(data) == Checksum(data) ? data : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private static int? _Tier(byte[] data, int slot)
    {
        int start = HEADER + slot * SLOT_SIZE;
        if (data[start + CREATED] != SET) return null;

        var records = Enumerable.Range(FIRST, RECORDS).Select(index => start + index * STRIDE).ToArray();
        int? Earned(uint id, int tier)
        {
            var matches = records.Where(offset => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset + LEVEL_ID)) == id).ToArray();
            if (matches.Length != UNIQUE_MATCH) return null;

            return data[matches[FIRST] + CLEARED] switch
            {
                EMPTY => NO_WINS,
                SET => tier,
                _ => null
            };
        }

        int? sticks = Earned(STICKS, STICKS_TIER), metal = Earned(METAL_SONIC, METAL_TIER), lyric = Earned(LYRIC, LYRIC_TIER);
        if (sticks == null || metal == null || lyric == null) return null;

        return Math.Max(lyric.Value, Math.Max(sticks.Value, metal.Value));
    }

    private static uint _CrcBit(uint value, int _) =>
        value % RADIX == EMPTY ? value / RADIX : BitHelper.Xor(value / RADIX, CRC_POLYNOMIAL);

    internal static uint Checksum(byte[] data)
    {
        uint crc = data.Skip(CHECKSUM_SIZE).Aggregate(uint.MaxValue, (state, value) =>
            BitHelper.Xor(state / BYTE_VALUES, TABLE[BitHelper.Mask(BitHelper.Xor(state, value), byte.MaxValue)]));
        return BitHelper.Xor(crc, uint.MaxValue);
    }
}
