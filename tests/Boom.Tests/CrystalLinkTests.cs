using Boom.Formats.Ctr;
using Boom.Wiiu;
using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class CrystalLinkTests
{
    private const string INVALID_LEVEL = "4";
    private const int FIRST = 0, SECOND = 1, COUNT = 4, PACKET = 8, SHORT = 7, INVALID = 4;
    private const byte TAG = 0xe7, PADDING = 0;

    internal static void Connection()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            Equal<int?>(null, CrystalSlot.Selected(temp.FullName));
            Equal(true, CrystalSlot.Select(temp.FullName, SECOND));
            Equal<int?>(SECOND, CrystalSlot.Selected(temp.FullName));
            Equal(false, CrystalSlot.Select(temp.FullName, INVALID));
            Equal<int?>(SECOND, CrystalSlot.Selected(temp.FullName));
            Equal(true, CrystalSlot.Select(temp.FullName, FIRST));
            Equal<int?>(FIRST, CrystalSlot.Selected(temp.FullName));
            Equal<int?>(null, new Library(temp.FullName).CrystalTier());
        }
        finally { temp.Delete(true); }

        Array.ForEach(Enumerable.Range(FIRST, COUNT).ToArray(), _CheckTier);
        var empty = new List<string>();
        CrystalLink.Append(empty, null);
        CrystalLink.Append(empty, INVALID);
        Equal(FIRST, empty.Count);
        Equal<int?>(null, CrystalLink.Parse([]));
        Equal(false, CrystalLink.Reply(new byte[PACKET], null));
        Equal(false, CrystalLink.Reply(new byte[PACKET], INVALID));
        Equal(false, CrystalLink.Reply(new byte[SHORT], FIRST));
    }

    private static void _CheckTier(int level)
    {
        var arguments = new List<string>();
        CrystalLink.Append(arguments, level);
        Equal<int?>(level, CrystalLink.Parse(arguments.ToArray()));
        Equal<int?>(null, CrystalLink.Parse([arguments[FIRST]]));
        Equal<int?>(null, CrystalLink.Parse([arguments[FIRST], INVALID_LEVEL]));
        byte[] reply = new byte[PACKET];
        Equal(true, CrystalLink.Reply(reply, level));
        byte[] expected = [TAG, PADDING, PADDING, PADDING, (byte)level, PADDING, PADDING, PADDING];
        Equal(true, expected.SequenceEqual(reply));
    }
}
