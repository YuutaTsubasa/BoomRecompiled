using static BitHelper;
using System.Diagnostics;

namespace Boom.Wiiu;

internal static class Gx2
{
    private const string ALLOCATOR_LOG = "[gx2] GX2R allocator 0x{0:X8} / 0x{1:X8}";
    private const string SWAP_LOG = "[gx2] swap {0} ({1} draws this frame)";
    private const string RENDER_STATS = "[gpu] {0} draws, {1} skipped, {2} programs, {3} texture uploads";
    private const string PEEK_VALUE = "{0:X8}={1:X2}";
    private const string GPU_PROFILE = "[gpu] last 300 frames: {0} GPU calls, guest waited {1:F0} ms, GPU busy {2:F0} ms (uploads {3:F0}, compiles {4:F0}, present {5:F0}, {6} write-backs; draw: program {7:F0}, targets+state {8:F0}, buffers {9:F0}, textures {10:F0}), wall {11:F1}s";

    private const int HEX_BASE = 16, FORMAT_MASK = 0x3F, BITS_PER_BYTE = 8, R4G4 = 0x02, R8 = 0x01;
    private const int SHORT_BITS = 16, A1RGB5 = 0x0C, RGBA4 = 0x0B, RGB5A1 = 0x0A, RGB565 = 0x08;
    private const int RG8 = 0x07, R16 = 0x05, WORD_BITS = 32, DEPTH32_STENCIL8 = 0x1C;
    private const int A2RGB10 = 0x1B, RGBA8 = 0x1A, RGB10A2 = 0x19, R11G11B10_FLOAT = 0x16;
    private const int DEPTH24_STENCIL8 = 0x11, RG16_FLOAT = 0x10, RG16 = 0x0F, R32_FLOAT = 0x0E, R32 = 0x0D;
    private const int PAIR_BITS = 64, RGBA16 = 0x1F, RG32_FLOAT = 0x1E, RG32 = 0x1D, QUAD_BITS = 128;
    private const int RGBA32 = 0x22, BC4 = 0x34, BC1 = 0x31, BC5 = 0x35, BC3 = 0x33, BC2 = 0x32;
    private const int DIMENSION = 0x00, WIDTH = 0x04, HEIGHT = 0x08, DEPTH = 0x0C, MIP_COUNT = 0x10;
    private const int FORMAT = 0x14, ANTIALIAS = 0x18, SURFACE_USE = 0x1C, TILE_MODE = 0x30;
    private const int DEPTH_USAGE = 4, LINEAR_SPECIAL = 0x10, MIN_SLICES = 1, VOLUME = 2, BASE_LEVEL = 0;
    private const int EMPTY_SIZE = 0, FIRST_OFFSET = 0, FIRST_OFFSET_LEVEL = 1, WORD_BYTES = 4;
    private const int MIP_TABLE = 0x40, MIP_LIMIT = 14, IMAGE_BYTES = 0x20, MIP_BYTES = 0x28;
    private const int ALIGNMENT = 0x38, PITCH = 0x3C, SD_HEIGHT = 480, SD_WIDTH = 640, SD_WIDE = 2;
    private const int SD_MODE = 1, HD_HEIGHT = 720, HD_WIDTH = 1280, HD_MODE = 3, FULL_HD_HEIGHT = 1080;
    private const int FULL_HD_WIDTH = 1920, FULL_HD_WIDE = 7, FULL_HD_INTERLACED = 6, FULL_HD_ALT = 5;
    private const int FULL_HD_MODE = 4, NO_SCALING = 0, FETCH_ATTRIBUTE = 0x20, FETCH_HEADER = 0x40;
    private const int SURFACE_WIDTH = 4, SURFACE_HEIGHT = 8, PAGE_PADDING = 0xFFF, TILE_EDGE = 8;
    private const int TILE_PADDING = 7, PAGE_BYTES = 0x1000, GPU_VERSION = 2, IMAGE_POINTER = 0x24;
    private const int NULL_POINTER = 0, MIP_POINTER = 0x2C, CREATED = 1;
    private const int ELEMENT_COUNT = 8, ELEMENT_BYTES = 4, BUFFER_ALIGNMENT = 0x100, BUFFER_DATA = 0x0C;
    private const int SCAN_BUFFER_COUNT = 1, RESET_COUNTER = 0, REPORT_INTERVAL = 300, INTRO_FRAMES = 5;
    private const int TEXTURE_PHASE = 3, BUFFER_PHASE = 2, TARGET_PHASE = 1, SWAP_INTERVAL = 1;
    private const int DRAW_FINISHED = 1;
    private const char LIST_SEPARATOR = ',';
    private const string PEEK_OPTION = "--peek8", MEMORY_LABEL = "[mem] ", SEPARATOR = " ";
    private const string PEEK_LABEL = "[peek] ";
    private const uint MIN_DIMENSION = 1u, MIN_LEVELS = 1u, TILED_2D = 4u, LINEAR_ALIGNED = 1u;
    private const uint LINEAR_MODE = 0u, FIRST_MIP = 1u, MIN_BUFFERS = 1u, PAD_WIDTH = 854u;
    private const uint PAGE_MASK = 0xFFFu, RESOURCE_FLAGS = 0xFFFF0000, FAILED = 0u, SUCCESS = 1u;
    private const double MS_PER_SECOND = 1000.0, REFRESH_HZ = 60.0, SLEEP_THRESHOLD = 0.5;

    private static uint _allocFn, _freeFn;
    private static long _swaps;
    private static readonly uint[] PEEK = _PeekArg();
    private static uint[] _PeekArg() { var a = GameLaunch.Arguments; var i = Array.IndexOf(a, PEEK_OPTION); return i >= 0 ? a[i + 1].Split(LIST_SEPARATOR).Select(s => Convert.ToUInt32(s, HEX_BASE)).ToArray() : []; }
    private static readonly Stopwatch CLOCK = Stopwatch.StartNew();
    private static double _nextVsyncMs;
    public static long Swaps => Interlocked.Read(ref _swaps);

    public static int FormatBits(uint format) => Mask(format, FORMAT_MASK) switch
    {
        R8 or R4G4 => BITS_PER_BYTE,
        R16 or RG8 or RGB565 or RGB5A1 or RGBA4 or A1RGB5 => SHORT_BITS,
        R32 or R32_FLOAT or RG16 or RG16_FLOAT or DEPTH24_STENCIL8 or R11G11B10_FLOAT or RGB10A2 or RGBA8 or A2RGB10 or DEPTH32_STENCIL8 => WORD_BITS,
        RG32 or RG32_FLOAT or RGBA16 => PAIR_BITS,
        RGBA32 => QUAD_BITS,
        BC1 or BC4 => PAIR_BITS,
        BC2 or BC3 or BC5 => QUAD_BITS,
        _ => WORD_BITS,
    };

    public static bool IsCompressed(uint format) => Mask(format, FORMAT_MASK) is >= BC1 and <= BC5;

    public static void CalcSurface(uint s)
    {
        var dim = M.R32(s + DIMENSION);
        var width = Math.Max(MIN_DIMENSION, M.R32(s + WIDTH));
        var height = Math.Max(MIN_DIMENSION, M.R32(s + HEIGHT));
        var depth = Math.Max(MIN_DIMENSION, M.R32(s + DEPTH));
        var mips = Math.Max(MIN_LEVELS, M.R32(s + MIP_COUNT));
        var format = M.R32(s + FORMAT);
        var aa = M.R32(s + ANTIALIAS);
        var use = M.R32(s + SURFACE_USE);
        var tileMode = M.R32(s + TILE_MODE);
        if (tileMode == 0)
        {
            tileMode = dim == 0 ? LINEAR_ALIGNED : TILED_2D;
            M.W32(s + TILE_MODE, tileMode);
        }

        var bits = ShiftLeft((uint)FormatBits(format), (int)aa);
        var compressed = IsCompressed(format);
        var isDepth = HasAny(use, DEPTH_USAGE);
        var hwMode = tileMode == LINEAR_SPECIAL ? LINEAR_MODE : tileMode;
        uint Slices(uint level) => dim == VOLUME ? Math.Max(MIN_SLICES, ShiftRight(depth, (int)level)) : depth;

        var (ew, eh) = Gpu.AddrLib.LevelElements(width, height, BASE_LEVEL, compressed);
        var level0 = Gpu.AddrLib.Compute(hwMode, bits, ew, eh, Slices(BASE_LEVEL), isDepth);
        ulong mipSize = EMPTY_SIZE;
        void AddLevels(uint start, uint end)
        {
            const uint halves = 2;
            if (start >= end) return;

            var level = start + (end - start) / halves;
            AddLevels(start, level);
            var (w, h) = Gpu.AddrLib.LevelElements(width, height, level, compressed);
            var mode = Gpu.AddrLib.MipTileMode(hwMode, bits, level, w, h, Slices(level));
            var info = Gpu.AddrLib.Compute(mode, bits, w, h, Slices(level), isDepth);
            mipSize = (mipSize + info.BaseAlign - 1) / info.BaseAlign * info.BaseAlign;
            if (level < MIP_LIMIT) M.W32(s + MIP_TABLE + (level - 1) * WORD_BYTES, level == FIRST_OFFSET_LEVEL ? FIRST_OFFSET : (uint)mipSize);
            mipSize += info.Size;
            AddLevels(level + 1, end);
        }

        AddLevels(FIRST_MIP, mips);

        M.W32(s + IMAGE_BYTES, (uint)level0.Size);
        M.W32(s + MIP_BYTES, (uint)mipSize);
        M.W32(s + ALIGNMENT, level0.BaseAlign);
        M.W32(s + PITCH, level0.Pitch);
    }

    [Export("gx2", "GX2CalcSurfaceSizeAndAlignment")]
    public static void CalcSurfaceSizeAndAlignment(Cpu c) => CalcSurface(c.r3);

    [Export("gx2", "GX2GetSurfaceFormatBits")]
    public static void GetSurfaceFormatBits(Cpu c) => c.r3 = (uint)FormatBits(c.r3);

    private static (uint W, uint H) _TvSize(uint mode) => mode switch
    {
        SD_MODE or SD_WIDE => (SD_WIDTH, SD_HEIGHT),
        HD_MODE => (HD_WIDTH, HD_HEIGHT),
        FULL_HD_MODE or FULL_HD_ALT or FULL_HD_INTERLACED or FULL_HD_WIDE => (FULL_HD_WIDTH, FULL_HD_HEIGHT),
        _ => (HD_WIDTH, HD_HEIGHT),
    };

    [Export("gx2", "GX2CalcTVSize")]
    public static void CalcTvSize(Cpu c)
    {
        var (w, h) = _TvSize(c.r3);
        var buffers = Math.Max(MIN_BUFFERS, c.r5);
        M.W32(c.r6, w * h * (uint)FormatBits(c.r4) / BITS_PER_BYTE * buffers);
        M.W32(c.r7, NO_SCALING);
    }

    [Export("gx2", "GX2CalcDRCSize")]
    public static void CalcDrcSize(Cpu c)
    {
        var buffers = Math.Max(MIN_BUFFERS, c.r5);
        M.W32(c.r6, PAD_WIDTH * SD_HEIGHT * (uint)FormatBits(c.r4) / BITS_PER_BYTE * buffers);
        M.W32(c.r7, NO_SCALING);
    }

    [Export("gx2", "GX2CalcFetchShaderSizeEx")]
    public static void CalcFetchShaderSize(Cpu c) => c.r3 = FETCH_HEADER + c.r3 * FETCH_ATTRIBUTE;

    [Export("gx2", "GX2CalcDepthBufferHiZInfo")]
    public static void CalcHiZ(Cpu c)
    {
        var w = M.R32(c.r3 + SURFACE_WIDTH);
        var h = M.R32(c.r3 + SURFACE_HEIGHT);
        M.W32(c.r4, Without((w + TILE_PADDING) / TILE_EDGE * ((h + TILE_PADDING) / TILE_EDGE) * WORD_BYTES + PAGE_PADDING, PAGE_MASK));
        M.W32(c.r5, PAGE_BYTES);
    }

    [Export("gx2", "GX2TempGetGPUVersion")]
    public static void GpuVersion(Cpu c) => c.r3 = GPU_VERSION;

    [Export("gx2", "GX2RSetAllocator")]
    public static void SetAllocator(Cpu c)
    {
        _allocFn = c.r3;
        _freeFn = c.r4;
        Log.Write(string.Format(ALLOCATOR_LOG, _allocFn, _freeFn));
    }

    private static uint _Allocate(Cpu c, uint flags, uint size, uint align)
    {
        if (_allocFn == 0) return Coreinit.AllocDefault(size, (int)align);

        var saved = _Save(c);
        var p = Guest.Call(c, _allocFn, flags, size, align);
        _Restore(c, saved);
        return p;
    }

    private static void _Release(Cpu c, uint flags, uint ptr)
    {
        if (ptr == 0) return;

        if (_freeFn == 0) { Coreinit.FreeDefault(ptr); return; }

        var saved = _Save(c);
        Guest.Call(c, _freeFn, flags, ptr);
        _Restore(c, saved);
    }

    private static (uint, uint, uint, uint, uint, uint) _Save(Cpu c) => (c.r3, c.r4, c.r5, c.r6, c.r7, c.lr);
    private static void _Restore(Cpu c, (uint, uint, uint, uint, uint, uint) s) => (_, c.r4, c.r5, c.r6, c.r7, c.lr) = s;

    [Export("gx2", "GX2RCreateSurface")]
    public static void RCreateSurface(Cpu c)
    {
        var s = c.r3;
        var flags = c.r4;
        CalcSurface(s);
        var size = M.R32(s + IMAGE_BYTES);
        var mipSize = M.R32(s + MIP_BYTES);
        var image = _Allocate(c, flags, size + mipSize, M.R32(s + ALIGNMENT));
        M.W32(s + IMAGE_POINTER, image);
        M.W32(s + MIP_POINTER, mipSize != 0 ? image + size : NULL_POINTER);
        M.W32(s + SURFACE_USE, Combine(M.R32(s + SURFACE_USE), Mask(flags, RESOURCE_FLAGS)));
        c.r3 = image != 0 ? SUCCESS : FAILED;
    }

    [Export("gx2", "GX2RCreateSurfaceUserMemory")]
    public static void RCreateSurfaceUserMemory(Cpu c)
    {
        CalcSurface(c.r3);
        M.W32(c.r3 + IMAGE_POINTER, c.r4);
        M.W32(c.r3 + MIP_POINTER, c.r5);
        c.r3 = CREATED;
    }

    [Export("gx2", "GX2RLockSurfaceEx")]
    public static void RLockSurface(Cpu c)
    {
        var s = c.r3;
        var level = (int)c.r4;
        c.r3 = level <= 0 ? M.R32(s + IMAGE_POINTER) : M.R32(s + MIP_POINTER) + (level == FIRST_OFFSET_LEVEL ? FIRST_OFFSET : M.R32(s + MIP_TABLE + (uint)(level - 1) * WORD_BYTES));
    }

    [Export("gx2", "GX2RDestroySurfaceEx")]
    public static void RDestroySurface(Cpu c)
    {
        var s = c.r3;
        _Release(c, c.r4, M.R32(s + IMAGE_POINTER));
        M.W32(s + IMAGE_POINTER, NULL_POINTER);
        M.W32(s + MIP_POINTER, NULL_POINTER);
    }

    [Export("gx2", "GX2RCreateBuffer")]
    public static void RCreateBuffer(Cpu c)
    {
        var b = c.r3;
        var flags = M.R32(b);
        var size = M.R32(b + ELEMENT_BYTES) * M.R32(b + ELEMENT_COUNT);
        var p = _Allocate(c, flags, size, BUFFER_ALIGNMENT);
        M.W32(b + BUFFER_DATA, p);
        c.r3 = p != 0 ? SUCCESS : FAILED;
    }

    [Export("gx2", "GX2RLockBufferEx")]
    public static void RLockBuffer(Cpu c) => c.r3 = M.R32(c.r3 + BUFFER_DATA);

    [Export("gx2", "GX2RDestroyBufferEx")]
    public static void RDestroyBuffer(Cpu c)
    {
        var b = c.r3;
        _Release(c, M.R32(b), M.R32(b + BUFFER_DATA));
        M.W32(b + BUFFER_DATA, NULL_POINTER);
    }

    [Export("gx2", "GX2AllocateTilingApertureEx")]
    public static void AllocateTilingAperture(Cpu c)
    {

        M.W32(c.r7, SCAN_BUFFER_COUNT);
        M.W32(c.r8, M.R32(c.r3 + IMAGE_POINTER));
    }

    [Export("gx2", "GX2SwapScanBuffers")]
    public static void SwapScanBuffers(Cpu c)
    {
        var n = Interlocked.Increment(ref _swaps);
        var draws = Interlocked.Exchange(ref Gpu.Gx2Draw.DrawsThisFrame, RESET_COUNTER);
        ReplayProbe.ACTIVE?.Swap(n, c, draws);
        if (n <= INTRO_FRAMES || n % REPORT_INTERVAL == 0) Log.Write(string.Format(SWAP_LOG, n, draws));
        Gpu.GpuThread.Invoke(Gpu.Renderer.Present);
        if (n % REPORT_INTERVAL == 0) Log.Write(string.Format(RENDER_STATS, Gpu.Renderer.Stats.Draws, Gpu.Renderer.Stats.Skipped, Gpu.Renderer.Stats.Programs, Gpu.Renderer.Stats.Uploads));
        if (n % REPORT_INTERVAL == 0) Log.Write(MEMORY_LABEL + Coreinit.HeapStats());
        if (n % REPORT_INTERVAL == 0 && PEEK.Length > 0) Log.Write(PEEK_LABEL + string.Join(SEPARATOR, PEEK.Select(a => string.Format(PEEK_VALUE, a, M.R8(a)))));
        if (n % REPORT_INTERVAL != 0) return;

        var calls = Interlocked.Exchange(ref Gpu.GpuThread.Calls, RESET_COUNTER);
        var wait = Interlocked.Exchange(ref Gpu.GpuThread.WaitTicks, RESET_COUNTER) * MS_PER_SECOND / System.Diagnostics.Stopwatch.Frequency;
        var busy = Interlocked.Exchange(ref Gpu.GpuThread.BusyTicks, RESET_COUNTER) * MS_PER_SECOND / System.Diagnostics.Stopwatch.Frequency;
        static double Ms(ref long t) => Interlocked.Exchange(ref t, RESET_COUNTER) * MS_PER_SECOND / System.Diagnostics.Stopwatch.Frequency;
        Log.Write(string.Format(GPU_PROFILE, calls, wait, busy, Ms(ref Gpu.Renderer.Stats.UploadTicks), Ms(ref Gpu.Renderer.Stats.CompileTicks), Ms(ref Gpu.Renderer.Stats.PresentTicks), Gpu.Renderer.Stats.WriteBacks, Ms(ref Gpu.Renderer.PHASE_TICKS[0]), Ms(ref Gpu.Renderer.PHASE_TICKS[TARGET_PHASE]), Ms(ref Gpu.Renderer.PHASE_TICKS[BUFFER_PHASE]), Ms(ref Gpu.Renderer.PHASE_TICKS[TEXTURE_PHASE]), CLOCK.Elapsed.TotalSeconds));
    }

    [Export("gx2", "GX2WaitForVsync")]
    [Export("gx2", "GX2WaitForFlip")]
    public static void WaitForVsync(Cpu c)
    {
        var now = CLOCK.Elapsed.TotalMilliseconds;
        if (_nextVsyncMs < now) _nextVsyncMs = now;
        _nextVsyncMs += MS_PER_SECOND / REFRESH_HZ / MenuStartup.Speed;
        var wait = _nextVsyncMs - now;
        if (wait <= SLEEP_THRESHOLD) return;

        Thread.Sleep(TimeSpan.FromMilliseconds(wait));
    }

    [Export("gx2", "GX2GetSwapStatus")]
    public static void GetSwapStatus(Cpu c)
    {
        var n = (uint)Swaps;
        if (c.r3 != 0) M.W32(c.r3, n);
        if (c.r4 != 0) M.W32(c.r4, n);
        var t = Guest.TimeBase(c);
        if (c.r5 != 0) M.W64(c.r5, t);
        if (c.r6 == 0) return;

        M.W64(c.r6, t);
    }

    [Export("gx2", "GX2GetSwapInterval")]
    public static void GetSwapInterval(Cpu c) => c.r3 = SWAP_INTERVAL;

    [Export("gx2", "GX2DrawDone")]
    public static void DrawDone(Cpu c)
    {
        Gpu.GpuThread.FlushCommands();
        c.r3 = DRAW_FINISHED;
    }

}
