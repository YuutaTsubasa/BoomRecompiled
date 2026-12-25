using Boom.Ctr.Gpu;

namespace Boom.Ctr;

public static unsafe partial class Display
{
    private const uint AUTO_STRIDE = 0;
    private const string TRANSFER_OPTION = "BOOM_PICA_REPLAY";
    internal static readonly bool TRANSFER_ENABLED = Environment.GetEnvironmentVariable(TRANSFER_OPTION) == LcdTransfer.MODE;
    private const string LCD_LOG = "[lcd] tick {0} screen {1} {2} transfer tick {3}";
    internal static long TransferTick => Interlocked.Read(ref _frame);
    private static LcdHistory.Snapshot? _topSource, _bottomSource;

    static partial void _BeginLcdRead(int screen, uint address, ref long ticket)
    {
        if (!TRANSFER_ENABLED || !CAPTURE_LAYOUT || !SCREENSHOT_FRAMES.Contains(_frame)) return;

        if (screen == TOP_SCREEN) _topSource = null;
        else _bottomSource = null;
        ticket = Pica.LCD_HISTORY.BeforeRead(address);
    }

    static partial void _EndLcdRead(int screen, long ticket)
    {
        if (!TRANSFER_ENABLED || !CAPTURE_LAYOUT || !SCREENSHOT_FRAMES.Contains(_frame)) return;

        var (address, stride, format) = LAST_INFO[screen];
        var native = (int)BitHelper.Mask(format, FORMAT_MASK);
        if (native is not (BGR8 or RGB565) || (screen == TOP_SCREEN && BitHelper.HasAny(format, WIDE_FLAG))) return;

        var bytes = native == BGR8 ? BGR_BYTES : PACKED_BYTES;
        if (stride != AUTO_STRIDE && stride != LCD_HEIGHT * bytes) return;

        var columns = screen == TOP_SCREEN ? TOP_WIDTH : BOTTOM_WIDTH;
        var length = columns * LCD_HEIGHT * (int)bytes;
        var status = Pica.LCD_HISTORY.AfterRead(address, ticket, columns, native, M.Span(address, length), out var snapshot);
        if (screen == TOP_SCREEN) _topSource = snapshot;
        else _bottomSource = snapshot;
        Runtime.Log(string.Format(LCD_LOG, _frame, screen, status, snapshot?.Frame));
    }

    internal static bool HasTransfer =>
        _topSource is { } top && _bottomSource is { } bottom && top.Kind == bottom.Kind;

    internal static void SaveTransfer(string directory)
    {
        if (_topSource is not { } top || _bottomSource is not { } bottom) return;

        File.WriteAllText(Path.Combine(directory, LcdTransfer.SOURCE), LcdTransfer.COMPUTE);
        using var file = File.Open(Path.Combine(directory, LcdTransfer.FILE_NAME), FileMode.CreateNew);
        top.Kind.Write(file, top.Pixels, bottom.Pixels);
    }
}
