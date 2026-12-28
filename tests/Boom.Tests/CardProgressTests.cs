using System.Buffers.Binary;
using Boom.Formats.Ctr;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class CardProgressTests
{
    private const string CRYSTAL = "sc", FIRE = "fi", FILE = "game_save.dat", RUN = "play", SAVE = "save";
    private const int FIRST = 1, SECOND = 2, THIRD = 3, NONE = 0;
    private const int QUARTER = 25, HALF = 50, NEARLY = 99, COMPLETE = 100;
    private const int SC_SIZE = 15752, FI_SIZE = 18392, SC_STEP = 5248, FI_STEP = 6128;
    private const int SC_FLAG = 5248, FI_FLAG = 6132, PROGRESS = 32;
    private const float LOW = .259f, MID = .509f, HIGH = .999f, FULL = 1f, NEW_GAME = 0f;
    private const byte USED = 1;
    private const uint SC_PARTIAL = 0x2D1D71A9, FI_PARTIAL = 0x9F5FA271;
    private const uint SC_ALL = 0xF2B458D8, FI_ALL = 0xF2CBF626;

    internal static void Completion()
    {
        _Check(CRYSTAL, SC_SIZE, SC_STEP, SC_FLAG, SC_PARTIAL, SC_ALL);
        _Check(FIRE, FI_SIZE, FI_STEP, FI_FLAG, FI_PARTIAL, FI_ALL);
    }

    private static void _Check(string game, int size, int step, int flag, uint partial, uint all)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var folder = Directory.CreateDirectory(Path.Combine(root.FullName, game, RUN, SAVE)).FullName;
            var path = Path.Combine(folder, FILE);
            Equal(NONE, CardProgress.Read(game, folder)!.Length);
            var bytes = new byte[size];
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, partial);
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(PROGRESS), LOW);
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(PROGRESS + step), MID);
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(PROGRESS + step + step), FULL);
            bytes[flag] = bytes[flag + step + step] = USED;
            File.WriteAllBytes(path, bytes);
            CardProgress[] expected = [new(FIRST, QUARTER), new(THIRD, COMPLETE)];
            Equal(true, expected.SequenceEqual(CardProgress.Read(game, folder)!));
            Equal(null, CardProgress.Read(game == FIRE ? CRYSTAL : FIRE, folder));
            bytes[flag + step] = USED;
            File.WriteAllBytes(path, bytes);
            Equal(null, CardProgress.Read(game, folder));

            BinaryPrimitives.WriteUInt32LittleEndian(bytes, all);
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(PROGRESS), NEW_GAME);
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(PROGRESS + step + step), HIGH);
            File.WriteAllBytes(path, bytes);
            expected = [new(FIRST, NONE), new(SECOND, HALF), new(THIRD, NEARLY)];
            Equal(true, expected.SequenceEqual(CardProgress.Read(game, folder)!));
            Equal(true, bytes.SequenceEqual(File.ReadAllBytes(path)));
            File.WriteAllBytes(path, bytes[..^1]);
            Equal(null, CardProgress.Read(game, folder));
        }
        finally { root.Delete(true); }
    }
}
