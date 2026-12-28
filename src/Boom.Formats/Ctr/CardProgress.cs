using System.Buffers.Binary;

namespace Boom.Formats.Ctr;

public readonly record struct CardProgress(int Slot, int Percent)
{
    private const string CRYSTAL = "sc", FIRE = "fi", FILE = "game_save.dat";
    private const int CRYSTAL_STRIDE = 5248, FIRE_STRIDE = 6128, FIRE_FLAG_PADDING = 4, CRYSTAL_FLAG_PADDING = 0;
    private const int CHECKSUM_BYTES = sizeof(uint);
    private const float FINISHED = 1f;
    private const int HEADER_SIZE = 8, SLOT_COUNT = 3, FRACTION_OFFSET = 32, FULL = 100;
    private const byte UNUSED = 0, USED = 1;

    public static CardProgress[]? Read(string game, string saveFolder)
    {
        if (game is not (CRYSTAL or FIRE)) return null;

        try
        {
            var folder = new DirectoryInfo(saveFolder);
            var run = folder.Parent;
            var title = run?.Parent;
            var file = Path.Combine(saveFolder, FILE);
            if (_Linked(title?.Parent) || _Linked(title) || _Linked(run) || _Linked(folder) ||
                File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint)) return null;

            var stride = game == CRYSTAL ? CRYSTAL_STRIDE : FIRE_STRIDE;
            using var stream = File.OpenRead(file);
            if (stream.Length != HEADER_SIZE + stride * SLOT_COUNT) return null;

            var data = new byte[stream.Length];
            stream.ReadExactly(data);
            if (BinaryPrimitives.ReadUInt32LittleEndian(data) != BitHelper.Crc32(data, CHECKSUM_BYTES)) return null;

            return _Slots(data, stride, game == FIRE ? FIRE_FLAG_PADDING : CRYSTAL_FLAG_PADDING);
        }
        catch (FileNotFoundException) { return []; }
        catch (DirectoryNotFoundException) { return []; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private static bool _Linked(DirectoryInfo? folder) => folder != null &&
        File.GetAttributes(folder.FullName).HasFlag(FileAttributes.ReparsePoint);

    private static CardProgress[]? _Slots(byte[] data, int stride, int flag)
    {
        var slots = Enumerable.Range(1, SLOT_COUNT).Select(slot =>
        {
            var used = data[slot * stride + flag];
            var offset = (slot - 1) * stride + FRACTION_OFFSET;
            var progress = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(offset));
            return (slot, used, progress);
        }).ToArray();
        if (slots.Any(s => s.used > USED || (s.used != UNUSED && s.progress is not (>= 0 and <= FINISHED)))) return null;

        return slots.Where(s => s.used == USED)
            .Select(s => new CardProgress(s.slot, (int)(s.progress * FULL))).ToArray();
    }
}
