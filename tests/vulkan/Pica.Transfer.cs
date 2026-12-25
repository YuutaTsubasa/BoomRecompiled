using Boom.Wiiu.Gpu;

namespace Boom.Ctr.Gpu;

public static unsafe partial class Pica
{
    internal static readonly LcdHistory LCD_HISTORY = new();
    private const uint RGB565_TRANSFER = 0x2004;

    static partial void _RecordLcdTransfer(uint src, uint dst, uint inW, uint inH, uint outW, uint outH, uint flags, ref long ticket)
    {
        if (!Display.TRANSFER_ENABLED) return;

        var kind = flags switch
        {
            RGB_TRANSFER or RAW_TRANSFER => LcdTransfer.CRYSTAL,
            RGB565_TRANSFER => LcdTransfer.FIRE,
            _ => default
        };
        var supported = inW == kind.Width && inH == kind.Height && outW == LCD_HEIGHT && outH is LCD_WIDTH or TOUCH_WIDTH;
        if (!supported)
        {
            LCD_HISTORY.Invalidate(dst);
            return;
        }

        var recorded = LcdHistory.NONE;
        GpuThread.Invoke(() => recorded = Surfaces.RecordTransfer(ToPhysical(src), dst, kind, outH));
        ticket = recorded;
    }

    static partial void _CompleteLcdTransfer(uint dst, int length, long ticket)
    {
        if (ticket == LcdHistory.NONE) return;

        LCD_HISTORY.Complete(dst, ticket, M.Span(dst, length), Display.TransferTick);
    }
}

internal static unsafe partial class Surfaces
{
    private const uint COLOR_RGBA = 0;

    internal static long RecordTransfer(uint source, uint destination, LcdTransfer transfer, uint columns)
    {
        var surface = ALL.Find(s => s.Address == source && !s.Depth && !s.CpuDirty && s.Format == COLOR_RGBA &&
            s.Scale == NATIVE_SCALE && s.Width == transfer.Width && s.Height >= columns);
        if (surface == null)
        {
            Pica.LCD_HISTORY.Invalidate(destination);
            return LcdHistory.NONE;
        }

        var length = (int)columns * LCD_HEIGHT * PicaTexture.TransferBytes((uint)transfer.Format);
        var (ticket, pixels) = Pica.LCD_HISTORY.Begin(destination, transfer, (int)columns, length);

        var (y, rows, offset) = transfer.SourceWindow(surface.Height);
        pixels.AsSpan(ORIGIN, offset).Clear();
        fixed (byte* p = pixels)
            Gl.GetTextureSubImage(surface.Native, BASE_LEVEL, ORIGIN, y, ORIGIN, transfer.Width, rows, GL_COUNT,
                Gl.RGBA, Gl.UNSIGNED_BYTE, pixels.Length - offset, p + offset);
        return ticket;
    }
}
