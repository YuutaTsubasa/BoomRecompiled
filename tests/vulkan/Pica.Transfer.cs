using Boom.Wiiu.Gpu;

namespace Boom.Ctr.Gpu;

public static unsafe partial class Pica
{
    private const uint RGB565_TRANSFER = 0x2004;

    static partial void _RecordLcdTransfer(uint src, uint dst, uint inW, uint inH, uint outW, uint outH, uint flags)
    {
        if (!Display.TRANSFER_ENABLED) return;

        var kind = flags switch
        {
            RGB_TRANSFER or RAW_TRANSFER => LcdTransfer.CRYSTAL,
            RGB565_TRANSFER => LcdTransfer.FIRE,
            _ => default
        };
        var supported = inW == kind.Width && inH == kind.Height && outW == LCD_HEIGHT && outH is LCD_WIDTH or TOUCH_WIDTH;
        GpuThread.Invoke(() => Surfaces.RecordTransfer(ToPhysical(src), dst, supported ? kind : null, outH));
    }
}

internal static unsafe partial class Surfaces
{
    internal readonly record struct Snapshot(LcdTransfer Kind, uint Columns, byte[] Pixels);
    private const int SLOT_LIMIT = 8;
    private const uint COLOR_RGBA = 0;
    private static readonly Dictionary<uint, Snapshot> TRANSFERS = [];

    internal static void RecordTransfer(uint source, uint destination, LcdTransfer? kind, uint columns)
    {
        TRANSFERS.Remove(destination, out var previous);
        if (kind is not { } transfer) return;

        var surface = ALL.Find(s => s.Address == source && !s.Depth && !s.CpuDirty && s.Format == COLOR_RGBA &&
            s.Scale == NATIVE_SCALE && s.Width == transfer.Width && s.Height >= columns);
        if (surface == null) return;

        if (TRANSFERS.Count >= SLOT_LIMIT) TRANSFERS.Clear();

        var (y, rows, offset) = transfer.SourceWindow(surface.Height);
        var size = transfer.Width * transfer.Height * RGBA_BYTES;
        var pixels = previous.Pixels?.Length == size ? previous.Pixels : new byte[size];
        pixels.AsSpan(ORIGIN, offset).Clear();
        fixed (byte* p = pixels)
            Gl.GetTextureSubImage(surface.Native, BASE_LEVEL, ORIGIN, y, ORIGIN, transfer.Width, rows, GL_COUNT,
                Gl.RGBA, Gl.UNSIGNED_BYTE, size - offset, p + offset);
        TRANSFERS[destination] = new(transfer, columns, pixels);
    }

    internal static Snapshot? FindTransfer(uint address, uint columns) =>
        TRANSFERS.TryGetValue(address, out var frame) && frame.Columns == columns ? frame : null;
}
