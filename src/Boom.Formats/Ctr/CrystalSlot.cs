namespace Boom.Formats.Ctr;

public static class CrystalSlot
{
    private const string NAME = "wiiu.slot", TEMP = ".tmp";
    private const int FIRST = 0, LAST = 2, ONE_BYTE = 1, INVALID = -1;

    public static int? Selected(string run)
    {
        try
        {
            using var file = File.OpenRead(Path.Combine(run, NAME));
            int slot = file.ReadByte();
            return file.Length == ONE_BYTE && slot is >= FIRST and <= LAST ? slot : INVALID;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return INVALID; }
    }

    public static bool Select(string run, uint slot)
    {
        if (slot > LAST) return false;

        var path = Path.Combine(run, NAME);
        try
        {
            File.WriteAllBytes(path + TEMP, [(byte)slot]);
            File.Move(path + TEMP, path, true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
