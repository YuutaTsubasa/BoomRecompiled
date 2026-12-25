using Boom.Ctr.Gpu;

namespace Boom.Ctr;

public static unsafe partial class Display
{
    private const uint AUTO_STRIDE = 0;
    private const string TRANSFER_OPTION = "BOOM_PICA_REPLAY";
    internal static readonly bool TRANSFER_ENABLED = Environment.GetEnvironmentVariable(TRANSFER_OPTION) == LcdTransfer.MODE;
    private static Surfaces.Snapshot? _topSource, _bottomSource;

    static partial void _SelectLcdSources()
    {
        if (!TRANSFER_ENABLED) return;

        _topSource = _SelectSource(TOP_SCREEN, TOP_WIDTH);
        _bottomSource = _SelectSource(BOTTOM_SCREEN, BOTTOM_WIDTH);
    }

    private static Surfaces.Snapshot? _SelectSource(int index, uint columns)
    {
        var (address, stride, format) = LAST_INFO[index];
        var source = Surfaces.FindTransfer(address, columns);
        if (source is not { } frame || (index == TOP_SCREEN && BitHelper.HasAny(format, WIDE_FLAG))) return null;

        var bytes = frame.Kind.Format == BGR8 ? BGR_BYTES : PACKED_BYTES;
        return BitHelper.Mask(format, FORMAT_MASK) == frame.Kind.Format &&
            (stride == AUTO_STRIDE || stride == LCD_HEIGHT * bytes) ? frame : null;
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
