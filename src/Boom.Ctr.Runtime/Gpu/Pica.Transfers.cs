using static BitHelper;

namespace Boom.Ctr.Gpu;

public static unsafe partial class Pica
{
    private struct TextureSpans(uint src, uint dst, uint size, uint inWidth, uint outWidth, uint inGap, uint outGap) : IWork
    {
        private readonly uint _inWidth = inWidth, _outWidth = outWidth;
        private uint _read, _source = src, _inLeft = inWidth, _outLeft = outWidth;
        public uint Destination = dst;

        public bool Step()
        {
            var n = Math.Min(Math.Min(_inLeft, _outLeft), size - _read);
            M.Span(_source, (int)n).CopyTo(M.Span(Destination, (int)n));
            _source += n;
            Destination += n;
            _read += n;
            _inLeft -= n;
            _outLeft -= n;
            if (_inLeft == 0) { _source += inGap; _inLeft = _inWidth; }

            if (_outLeft == 0) { Destination += outGap; _outLeft = _outWidth; }

            return _read < size;
        }
    }

    private readonly struct TransferRows(uint src, uint dst, uint inW, uint inH, uint outW, uint outH,
        uint inFmt, uint outFmt, uint inBpp, uint outBpp, int sx, int sy, bool flip, bool linearIn) : IPixelVisitor
    {
        public void Visit(int index)
        {
            uint y = (uint)index;
            var row = new TransferPixels(src, dst, inW, inH, outW, y, flip ? outH - 1 - y : y,
                inFmt, outFmt, inBpp, outBpp, sx, sy, linearIn);
            PixelTraversal.Apply(ref row, FIRST, (int)outW);
        }
    }

    private readonly struct TransferPixels(uint src, uint dst, uint inW, uint inH, uint outW, uint y, uint oy,
        uint inFmt, uint outFmt, uint inBpp, uint outBpp, int sx, int sy, bool linearIn) : IPixelVisitor
    {
        public void Visit(int index)
        {
            uint x = (uint)index;
            var ix = (int)ShiftLeft(x, sx);
            var iy = (int)ShiftLeft(y, sy);
            if (ix >= inW || iy >= inH) return;

            int r = CLEAR, g = CLEAR, b = CLEAR, a = CLEAR, n = CLEAR;
            _Accumulate(ix, iy, ref r, ref g, ref b, ref a, ref n);
            if (sx > 0) _Accumulate(ix + 1, iy, ref r, ref g, ref b, ref a, ref n);
            if (sy > 0)
            {
                _Accumulate(ix, iy + 1, ref r, ref g, ref b, ref a, ref n);
                if (sx > 0) _Accumulate(ix + 1, iy + 1, ref r, ref g, ref b, ref a, ref n);
            }

            var dstAt = linearIn ? dst + PicaTexture.TiledOffset((int)x, (int)oy, (int)outW, (int)outBpp) : dst + (oy * outW + x) * outBpp;
            PicaTexture.WritePixel(outFmt, dstAt, (byte)(r / n), (byte)(g / n), (byte)(b / n), (byte)(a / n));
        }

        private void _Accumulate(int px, int py, ref int r, ref int g, ref int b, ref int a, ref int n)
        {
            var at = linearIn ? src + (uint)(py * inW + px) * inBpp : src + PicaTexture.TiledOffset(px, py, (int)inW, (int)inBpp);
            var c = PicaTexture.ReadPixel(inFmt, at);
            r += c.R; g += c.G; b += c.B; a += c.A; n++;
        }
    }

    private const int INPUT_SHIFT = 8, OUTPUT_SHIFT = 12, SCALE_X = 1, SCALE_XY = 2, DOWNSAMPLE = 1;
    private const int DIRECT = 0, FLIP_Y = 1, LINEAR_INPUT = 2, TEXTURE_COPY = 8;
    private const int SNAPSHOT_MASK = 0x0300000b;
    private const int SECOND_LCD = 0x300000, MAX_TRANSFER = 0x2000000, COPY_UNIT = 16;

    private const string TRANSFER_INFO = "[gx] display transfer 0x{0:X8} {1}x{2} -> 0x{3:X8} {4}x{5} flags 0x{6:X8}";
    private const string TRANSFER_ERROR = "display transfer 0x{0:X8} -> 0x{1:X8} unmapped";
    private const string TRANSFER_MODE_WARNING = "display transfer in texture-copy mode";

    private static readonly bool TRANSFER_LOG = Environment.GetEnvironmentVariable("BOOM_GX_LOG") is { Length: > 0 } v && v != "0";
    private static readonly int TRANSFER_LOG_LIMIT = int.TryParse(Environment.GetEnvironmentVariable("BOOM_GX_LOG"), out var n) && n > 1 ? n : 60;
    private static int _transfersLogged;

    static partial void _RecordLcdTransfer(uint src, uint dst, uint inW, uint inH, uint outW, uint outH, uint flags, ref long ticket);
    static partial void _CompleteLcdTransfer(uint dst, int length, long ticket);

    public static void DisplayTransfer(uint src, uint dst, uint inDims, uint outDims, uint flags)
    {
        uint inW = Mask(inDims, HALF_MASK), inH = ShiftRight(inDims, HALF_BITS), outW = Mask(outDims, HALF_MASK), outH = ShiftRight(outDims, HALF_BITS);
        if (TRANSFER_LOG && Interlocked.Increment(ref _transfersLogged) <= TRANSFER_LOG_LIMIT)
            Runtime.Log(string.Format(TRANSFER_INFO, src, inW, inH, dst, outW, outH, flags));
        var inFmt = Extract(flags, INPUT_SHIFT, TYPE_MASK);
        var outFmt = Extract(flags, OUTPUT_SHIFT, TYPE_MASK);
        var inBpp = (uint)PicaTexture.TransferBytes(inFmt);
        var outBpp = (uint)PicaTexture.TransferBytes(outFmt);
        if (inW == 0 || inH == 0 || outW == 0 || outH == 0) return;

        if (M.Region(src).Size == 0 || M.Region(dst).Size == 0) { Warn(string.Format(TRANSFER_ERROR, src, dst)); return; }

        const long noTransfer = 0;
        long ticket = noTransfer;
        _RecordLcdTransfer(src, dst, inW, inH, outW, outH, flags, ref ticket);
        if (_FastCopy(src, dst, inW, inH, outW, outH, flags))
        {
            _CompleteLcdTransfer(dst, (int)(outW * outH * outBpp), ticket);
            return;
        }

        _FlushSource(src, dst, outW, outH, flags, inW * inH * inBpp);
        var scale = Extract(flags, PACKED_BITS, PAIR_MASK);
        int sx = scale is SCALE_X or SCALE_XY ? DOWNSAMPLE : DIRECT, sy = scale == SCALE_XY ? DOWNSAMPLE : DIRECT;
        var flip = HasAny(flags, FLIP_Y);
        var linearIn = HasAny(flags, LINEAR_INPUT);
        if (HasAny(flags, TEXTURE_COPY)) { Warn(TRANSFER_MODE_WARNING); return; }

        outW = ShiftRight(outW, sx);
        outH = ShiftRight(outH, sy);
        if (!LcdPixels.TryCopy(src, dst, inW, inH, outW, outH, flags))
        {
            var rows = new TransferRows(src, dst, inW, inH, outW, outH, inFmt, outFmt, inBpp, outBpp, sx, sy, flip, linearIn);
            PixelTraversal.Apply(ref rows, FIRST, (int)outH);
        }

        InvalidateRange(dst, outW * outH * outBpp);
        _CompleteLcdTransfer(dst, (int)(outW * outH * outBpp), ticket);
    }

    private static bool _FastCopy(uint src, uint dst, uint inW, uint inH, uint outW, uint outH, uint flags)
    {
        if (MenuStartup.Waiting && flags is LcdPixels.RGB_TRANSFER or LcdPixels.RAW_TRANSFER && inW == LCD_HEIGHT && inH == LCD_WIDTH &&
            outW == inW && outH is LcdPixels.TOUCH_WIDTH or LCD_WIDTH && dst >= Runtime.VRAM_BASE &&
            dst <= Runtime.VRAM_BASE + VRAM_SIZE - outW * outH * RGB_BYTES)
        {
            var copied = false;
            GpuThread.Invoke(() => copied = Surfaces.CopyScreen(ToPhysical(src), dst, (int)outH));
            return copied;
        }

        return false;
    }

    private static void _FlushSource(uint src, uint dst, uint outW, uint outH, uint flags, uint bytes)
    {
        if (ScreenComposition.HighResolution && outW == LCD_HEIGHT && outH == LCD_WIDTH && !HasAny(flags, SNAPSHOT_MASK) &&
            (dst == Runtime.VRAM_BASE || dst == Runtime.VRAM_BASE + SECOND_LCD))
        {
            var source = ToPhysical(src);
            GpuThread.Invoke(() =>
            {
                Surfaces.SnapshotLcd(source, dst);
                Surfaces.Flush(source, bytes);
            });
        }
        else FlushRange(src, bytes);
    }

    public static void TextureCopy(uint src, uint dst, uint size, uint inDims, uint outDims)
    {
        if (size == 0 || size > MAX_TRANSFER || M.Region(src).Size == 0 || M.Region(dst).Size == 0) return;

        uint inWidth = Mask(inDims, HALF_MASK) * COPY_UNIT, inGap = ShiftRight(inDims, HALF_BITS) * COPY_UNIT;
        uint outWidth = Mask(outDims, HALF_MASK) * COPY_UNIT, outGap = ShiftRight(outDims, HALF_BITS) * COPY_UNIT;
        if (inWidth == 0) inWidth = size;
        if (outWidth == 0) outWidth = size;
        FlushRange(src, size + (size / inWidth + 1) * inGap);
        var spans = new TextureSpans(src, dst, size, inWidth, outWidth, inGap, outGap);
        WorkBatch.Run(ref spans, size);
        InvalidateRange(dst, spans.Destination - dst);
    }
}
