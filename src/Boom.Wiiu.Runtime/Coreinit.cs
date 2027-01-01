using static BitHelper;
using System.Collections.Concurrent;
using System.Text;

namespace Boom.Wiiu;

internal static partial class Coreinit
{
    private sealed class GuestEvent(uint address, bool autoReset, bool signaled)
    {
        public readonly uint Address = address;
        public readonly bool AutoReset = autoReset;
        private bool _signaled = signaled;
        public bool Signaled
        {
            get => _signaled;
            set { _signaled = value; M.W32(Address + EVENT_VALUE, value ? TRUE : FALSE); }
        }
    }

    private sealed class MessageQueue(uint capacity)
    {
        public readonly uint Capacity = capacity;
        public readonly Queue<byte[]> Messages = new();
    }

    private const int QUARTERS_PER_MS = 4;
    private const ulong POLL_TICKS = Guest.TIMER_HZ / (MS_PER_SECOND * QUARTERS_PER_MS);
    private const uint FALSE = 0u, TRUE = 1u, MEM1_END = 0xF6000000, MEM1_START = 0xF4000000;
    private const uint CACHE_LINE_MASK = 31u, WORD_MASK = 3u, FILE_LOCK = 0x80000000u;
    private const uint UNSUPPORTED_DATA = 0xBAD10001;
    private const int EVENT_VALUE = 0x0C, HEAP_HEADER = 0x40, SYSTEM_INFO_BYTES = 0x20;
    private const int BUS_CLOCK = 248_625_000, BUS_RATE = 0, CORE_CLOCK = 1_243_125_000, CORE_RATE = 4;
    private const int INITIAL_TIME = 0, BASE_TIME = 8, WORD_BITS = 32, CACHE_PADDING = 31, MIB = 1048576;
    private const int WORD_BYTES = 4, DEFAULT_ALIGNMENT = 0x40, WORD_PADDING = 3, UNKNOWN_SIZE = 0;
    private const int UNCACHED = 1, FIRST_HEAP = 0, HALVES = 2, FREE_HEAD = 1, FREE_TAIL = 2;
    private const int SUCCESS = 1, NO_RESULT = 0, THREAD_NAME = 0x5C0, MS_PER_SECOND = 1000;
    private const int MIN_SLEEP = 1, SPECIFIC_MASK = 15, NAME = 0x04, NO_OWNER = 0, MUTEX_OWNER = 0x1C;
    private const int UNLOCKED = 0, MUTEX_DEPTH = 0x20, AUTO_RESET = 1, EVENT_MODE = 0x20;
    private const int EVENT_TAG = 0x65566E54, NO_NAME = 0, NS_PER_TICK = 100, SEMAPHORE_TAG = 0x73506852;
    private const int SEMAPHORE_COUNT = 0x0C, EMPTY = 0, DEFAULT_CAPACITY = 16, BLOCKING = 1, FAILED = 0;
    private const int MESSAGE_BYTES = 16, SECOND = 0x00, MINUTE = 0x04, HOUR = 0x08, DAY = 0x0C;
    private const int MONTH = 0x10, YEAR = 0x14, WEEKDAY = 0x18, YEAR_DAY = 0x1C, MILLISECOND = 0x20;
    private const int US_PER_MS = 1000, TICKS_PER_US = 10, MICROSECOND = 0x24;
    private const int TITLE_VERSION = 0x21201000, REPORT_ARG = 1, PANIC_ARG = 3, EXTENSION_SIZE = 4;
    private const int MODULE_BYTES = 8;
    private const char NEWLINE = '\n';
    private const string REPORT_PREFIX = "[OSReport] ", CONSOLE_PREFIX = "[console] ";
    private const string EXTENSION = ".rpl", UNKNOWN_MODULE = "?";

    private const string THREAD_LOG = "[thread] 0x{0:X8} is \"{1}\"";
    private static GuestHeap _defaultHeap = null!;
    private static GuestHeap _mem1Heap = null!;
    private static readonly ConcurrentDictionary<uint, GuestHeap> HEAPS = new();
    private const string HEAP_STATS = "default heap free {0} MiB (largest {1} MiB), {2} heaps";
    private const string FREE_LOG = "[mem] free of unknown block 0x{0:X8}";
    private const string CREATED_LOG = "exp heap created 0x{0:X8}-0x{1:X8}";
    private const string BAD_HEAP = "unknown heap handle 0x{0:X8}";
    private const string FATAL_LOG = "OSFatal: {0}";
    private const string ACQUIRE_LOG = "[dynload] acquire {0} -> 0x{1:X8}";
    private const string EXPORT_NAME = "{0}.{1}";
    private const string DATA_LOG = "[dynload] data export {0} not supported";

    private static uint _defaultHeapHandle, _mem1HeapHandle, _systemInfo;

    public static void Initialize()
    {
        _defaultHeap = new GuestHeap(Runtime.DEFAULT_HEAP_START, Runtime.DEFAULT_HEAP_END);
        _mem1Heap = new GuestHeap(MEM1_START, MEM1_END);
        _defaultHeapHandle = SystemHeap.Alloc(HEAP_HEADER);
        _mem1HeapHandle = SystemHeap.Alloc(HEAP_HEADER);
        HEAPS[_defaultHeapHandle] = _defaultHeap;
        HEAPS[_mem1HeapHandle] = _mem1Heap;

        _systemInfo = SystemHeap.Alloc(SYSTEM_INFO_BYTES);
        M.W32(_systemInfo + BUS_RATE, BUS_CLOCK);
        M.W32(_systemInfo + CORE_RATE, CORE_CLOCK);
        M.W64(_systemInfo + BASE_TIME, INITIAL_TIME);
    }

    private static void _Return64(Cpu c, ulong v)
    {
        c.r3 = (uint)ShiftRight(v, WORD_BITS);
        c.r4 = (uint)v;
    }

    [Export("coreinit", "memcpy")]
    [Export("coreinit", "memmove")]
    [Export("coreinit", "OSBlockMove")]
    public static void Memmove(Cpu c)
    {
        if (c.r5 == 0) return;

        if (c.lr == Runtime.RoadNormalCopy && c.lr != RoadNormal.UNKNOWN && RoadNormal.TryCopyOppositeNormal(c)) return;

        M.Span(c.r4, (int)c.r5).CopyTo(M.Span(c.r3, (int)c.r5));
        const uint usGfdPixelCopyReturn = 0x04158704;
        if (c.lr != usGfdPixelCopyReturn) return;

        Gpu.Gl.RecordPixelSource(c.r3, c.r4);
    }

    [Export("coreinit", "memset")]
    [Export("coreinit", "OSBlockSet")]
    public static void Memset(Cpu c)
    {
        if (c.r5 == 0) return;

        M.Span(c.r3, (int)c.r5).Fill((byte)c.r4);
    }

    [Export("coreinit", "DCFlushRange")]
    [Export("coreinit", "DCFlushRangeNoSync")]
    [Export("coreinit", "DCStoreRange")]
    [Export("coreinit", "DCTouchRange")]
    [Export("coreinit", "OSMemoryBarrier")]
    [Export("coreinit", "OSCoherencyBarrier")]
    [Export("coreinit", "OSEnforceInorderIO")]
    [Export("coreinit", "OSEnableHomeButtonMenu")]
    [Export("coreinit", "OSSavesDone_ReadyToRelease")]
    [Export("coreinit", "OSDynLoad_Release")]
    public static void Nothing(Cpu c) { }

    [Export("coreinit", "DCZeroRange")]
    public static void DcZeroRange(Cpu c)
    {
        var start = Without(c.r3, CACHE_LINE_MASK);
        var end = Without(c.r3 + c.r4 + CACHE_PADDING, CACHE_LINE_MASK);
        M.Span(start, (int)(end - start)).Clear();
    }

    public static uint AllocDefault(uint size, int align) => _defaultHeap.Alloc(size, align);
    public static string HeapStats() => string.Format(HEAP_STATS, _defaultHeap.TotalFree() / MIB, _defaultHeap.LargestFree(WORD_BYTES) / MIB, HEAPS.Count);
    public static void FreeDefault(uint ptr) => _defaultHeap.Free(ptr);

    [Export("coreinit", "MEMAllocFromDefaultHeap")]
    public static void MemAllocDefault(Cpu c) => c.r3 = _defaultHeap.Alloc(c.r3, DEFAULT_ALIGNMENT);

    [Export("coreinit", "MEMAllocFromDefaultHeapEx")]
    public static void MemAllocDefaultEx(Cpu c) => c.r3 = _defaultHeap.Alloc(c.r3, (int)c.r4);

    [Export("coreinit", "MEMFreeToDefaultHeap")]
    public static void MemFreeDefault(Cpu c)
    {
        if (c.r3 == 0 || _defaultHeap.Free(c.r3)) return;

        Log.Write(string.Format(FREE_LOG, c.r3));
    }

    [Export("coreinit", "MEMCreateExpHeapEx")]
    public static void MemCreateExpHeap(Cpu c)
    {
        var start = Without(c.r3 + WORD_PADDING, WORD_MASK);
        var end = c.r3 + c.r4;

        HEAPS[start] = new GuestHeap(start + HEAP_HEADER, end);
        if (M.CHECKED && M.Watch >= start && M.Watch < end) M.Note(string.Format(CREATED_LOG, start, end));
        c.r3 = start;
    }

    [Export("coreinit", "MEMDestroyExpHeap")]
    public static void MemDestroyExpHeap(Cpu c) => HEAPS.TryRemove(c.r3, out _);

    private static GuestHeap _HeapOf(uint handle) =>
        HEAPS.TryGetValue(handle, out var h) ? h : throw new GuestException(string.Format(BAD_HEAP, handle));

    [Export("coreinit", "MEMAllocFromExpHeapEx")]
    public static void MemAllocExp(Cpu c) => c.r3 = _HeapOf(c.r3).Alloc(c.r4, (int)c.r5);

    [Export("coreinit", "MEMFreeToExpHeap")]
    public static void MemFreeExp(Cpu c)
    {
        if (c.r4 == 0) return;

        _HeapOf(c.r3).Free(c.r4);
    }

    [Export("coreinit", "MEMGetAllocatableSizeForExpHeapEx")]
    public static void MemAllocatable(Cpu c) => c.r3 = _HeapOf(c.r3).LargestFree((int)c.r4);

    [Export("coreinit", "MEMGetTotalFreeSizeForExpHeap")]
    public static void MemTotalFree(Cpu c) => c.r3 = _HeapOf(c.r3).TotalFree();

    [Export("coreinit", "MEMGetSizeForMBlockExpHeap")]
    public static void MemBlockSize(Cpu c)
    {

        c.r3 = _HeapContaining(c.r3)?.SizeOf(c.r3) ?? UNKNOWN_SIZE;
    }

    private static GuestHeap[] _byAddress = [];
    private static int _byAddressCount = -UNCACHED;

    private static GuestHeap? _HeapContaining(uint ptr)
    {
        var list = _byAddress;
        if (_byAddressCount != HEAPS.Count)
        {
            list = HEAPS.Values.OrderBy(h => h.Start).ToArray();
            _byAddress = list;
            _byAddressCount = list.Length;
        }

        static GuestHeap? Locate(GuestHeap[] heaps, uint address, int lo, int hi)
        {
            if (lo > hi) return hi < 0 ? null : heaps[hi];

            var mid = (lo + hi) / HALVES;
            return heaps[mid].Start <= address
                ? Locate(heaps, address, mid + 1, hi)
                : Locate(heaps, address, lo, mid - 1);
        }

        var best = Locate(list, ptr, FIRST_HEAP, list.Length - 1);
        if (best is not null && ptr < best.End) return best;

        return _FindNested(list, ptr);
    }

    private static GuestHeap? _FindNested(GuestHeap[] list, uint ptr) =>
        Array.Find(list, h => ptr >= h.Start && ptr < h.End && h.SizeOf(ptr) != 0);

    private static readonly ConcurrentDictionary<uint, (List<uint> Head, List<uint> Tail)> FRAME_BLOCKS = new();

    private static (List<uint> Head, List<uint> Tail) _FrameOf(uint heap) => FRAME_BLOCKS.GetOrAdd(heap, _ => (new(), new()));

    [Export("coreinit", "MEMAllocFromFrmHeapEx")]
    public static void MemAllocFrm(Cpu c)
    {
        var align = (int)c.r5;
        var p = _HeapOf(c.r3).Alloc(c.r4, Math.Max(WORD_BYTES, Math.Abs(align)));
        if (p != 0)
        {
            var f = _FrameOf(c.r3);
            lock (f.Head) (align < 0 ? f.Tail : f.Head).Add(p);
        }

        c.r3 = p;
    }

    [Export("coreinit", "MEMGetAllocatableSizeForFrmHeapEx")]
    public static void MemAllocatableFrm(Cpu c) => c.r3 = _HeapOf(c.r3).LargestFree(Math.Max(WORD_BYTES, Math.Abs((int)c.r4)));

    [Export("coreinit", "MEMFreeToFrmHeap")]
    public static void MemFreeFrm(Cpu c)
    {
        var heap = _HeapOf(c.r3);
        var f = _FrameOf(c.r3);
        lock (f.Head)
        {
            if (HasAny(c.r4, FREE_HEAD)) { f.Head.ForEach(p => heap.Free(p)); f.Head.Clear(); }

            if (HasAny(c.r4, FREE_TAIL)) { f.Tail.ForEach(p => heap.Free(p)); f.Tail.Clear(); }
        }
    }

    [Export("coreinit", "MEMGetBaseHeapHandle")]
    public static void MemBaseHeap(Cpu c) => c.r3 = c.r3 == 0 ? _mem1HeapHandle : _defaultHeapHandle;
}
