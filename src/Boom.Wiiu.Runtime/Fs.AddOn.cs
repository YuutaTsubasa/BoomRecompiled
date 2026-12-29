using Boom.Formats.Wiiu;

namespace Boom.Wiiu;

internal static partial class Fs
{
    private const int AOC_WORD = sizeof(uint), AOC_INDEX = sizeof(ushort);
    private const string AOC = "nn_aoc";
    private const int AOC_RECORD = 104, AOC_PATH = 14, AOC_GROUP = 8, AOC_VERSION = 12;
    private const uint ONE_TITLE = 1, NO_TITLES = 0, INVALID_AOC = 0x80000000;
    private const int AOC_PATH_SIZE = 25, MAX_REQUESTS = 256;
    private static LyricAddOn? _addOn;

    private static void _OpenAddOnContent(string path, WiiUContent content)
    {
        const string message = "[aoc] add-on status: ";
        _addOn = LyricAddOn.OpenForGame(path, content, out var status,
            Environment.GetEnvironmentVariable(LyricAddOn.FOLDER_SETTING),
            Environment.GetEnvironmentVariable(LyricAddOn.TICKET_SETTING));
        if (status == AddOnStatus.NotFound && !GameLaunch.Arguments.Contains(LyricAddOn.OPTION)) return;

        Log.Write(message + status);
    }

    private static int _ReadContent(FstFile file, long position, Span<byte> buffer)
    {
        CONTENT_LOCK.EnterReadLock();
        try
        {
            var content = _content ?? throw new GuestExitException(Threads.ExitCode);
            if (_addOn != null && file.Path.StartsWith(LyricAddOn.VOLUME, StringComparison.OrdinalIgnoreCase))
                return _addOn.ReadAt(file, position, buffer);

            return content.ReadAt(file, position, buffer);
        }
        finally { CONTENT_LOCK.ExitReadLock(); }
    }

    [Export(AOC, "AOC_Initialize")]
    [Export(AOC, "AOC_Finalize")]
    [Export(AOC, "AOC_CloseTitle")]
    private static void _AocOk(Cpu c) => c.r3 = STATUS_OK;

    [Export(AOC, "AOC_CalculateWorkBufferSize")]
    private static void _WorkSize(Cpu c)
    {
        const uint overhead = 128, item = 97;
        c.r3 = overhead + item * Math.Min(c.r3, MAX_REQUESTS);
    }

    [Export(AOC, "AOC_ListTitle")]
    private static void _ListAddOns(Cpu c)
    {
        var count = c.r3;
        var record = c.r4;
        c.r3 = INVALID_AOC;
        if (!M.IsMapped(count, AOC_WORD)) return;

        _EnsureDisc();
        M.W32(count, NO_TITLES);
        if (_addOn is { } pack && c.r5 != NO_TITLES)
        {
            if (!M.IsMapped(record, AOC_RECORD)) return;

            M.Span(record, AOC_RECORD).Clear();
            M.W64(record, LyricAddOn.TITLE);
            M.W32(record + AOC_GROUP, pack.Group);
            M.W16(record + AOC_VERSION, (ushort)pack.Version);
            M.WriteCString(record + AOC_PATH, LyricAddOn.MOUNT);
            M.W32(count, ONE_TITLE);
        }

        c.r3 = STATUS_OK;
    }

    [Export(AOC, "AOC_OpenTitle")]
    private static void _OpenAddOn(Cpu c)
    {
        var path = c.r3;
        c.r3 = INVALID_AOC;
        if (_addOn == null || !M.IsMapped(c.r4, AOC_RECORD) || M.R64(c.r4) != LyricAddOn.TITLE ||
            !M.IsMapped(path, AOC_PATH_SIZE)) return;

        M.WriteCString(path, LyricAddOn.MOUNT);
        c.r3 = STATUS_OK;
    }

    [Export(AOC, "AOC_GetPurchaseInfo")]
    private static void _CheckEntries(Cpu c)
    {
        const int wordBits = 32;
        var output = c.r3;
        var requested = c.r7;
        var count = c.r8;
        c.r3 = INVALID_AOC;
        if (_addOn is not { } pack || count is NO_TITLES or > MAX_REQUESTS ||
            BitHelper.Combine(BitHelper.ShiftLeft((ulong)c.r5, wordBits), c.r6) != LyricAddOn.TITLE ||
            !M.IsMapped(requested, count * AOC_INDEX) || !M.IsMapped(output, count * AOC_WORD)) return;

        Array.ForEach(Enumerable.Range(STATUS_OK, (int)count).ToArray(), i =>
        {
            var entry = M.R16(requested + (uint)i * AOC_INDEX);
            M.W32(output + (uint)i * AOC_WORD, pack.Includes(entry) ? ONE_TITLE : NO_TITLES);
        });
        c.r3 = STATUS_OK;
    }
}
