using static BitHelper;
using System.Collections.Concurrent;
using System.Text;

namespace Boom.Wiiu;

internal static partial class Coreinit
{
    [Export("coreinit", "OSCompareAndSwapAtomicEx64")]
    public static void OsCas64(Cpu c)
    {

        lock (LOCKS)
        {
            var current = M.R64(c.r3);
            var expected = Combine(ShiftLeft((ulong)c.r5, WORD_BITS), c.r6);
            if (c.r9 != 0) M.W64(c.r9, current);
            if (current == expected) { M.W64(c.r3, Combine(ShiftLeft((ulong)c.r7, WORD_BITS), c.r8)); c.r3 = SUCCESS; }
            else c.r3 = FAILED;
        }
    }

    [Export("coreinit", "OSSwapAtomic64")]
    public static void OsSwap64(Cpu c)
    {
        lock (LOCKS)
        {
            var old = M.R64(c.r3);
            M.W64(c.r3, Combine(ShiftLeft((ulong)c.r5, WORD_BITS), c.r6));
            _Return64(c, old);
        }
    }

    [Export("coreinit", "OSAddAtomic64")]
    public static void OsAdd64(Cpu c)
    {
        lock (LOCKS)
        {
            var old = M.R64(c.r3);
            M.W64(c.r3, old + Combine(ShiftLeft((ulong)c.r5, WORD_BITS), c.r6));
            _Return64(c, old);
        }
    }

    private static readonly object INTERRUPT_LOCK = new();

    [Export("coreinit", "OSDisableInterrupts")]
    public static void OsDisableInterrupts(Cpu c)
    {
        var outer = !Monitor.IsEntered(INTERRUPT_LOCK);
        if (outer) Monitor.Enter(INTERRUPT_LOCK);
        c.r3 = outer ? TRUE : FALSE;
    }

    [Export("coreinit", "OSRestoreInterrupts")]
    public static void OsRestoreInterrupts(Cpu c)
    {
        if (c.r3 == 0 || !Monitor.IsEntered(INTERRUPT_LOCK)) return;

        Monitor.Exit(INTERRUPT_LOCK);
    }

    [Export("coreinit", "OSIsInterruptEnabled")]
    public static void OsIsInterruptEnabled(Cpu c) => c.r3 = Monitor.IsEntered(INTERRUPT_LOCK) ? FALSE : TRUE;

    [Export("coreinit", "OSGetTime")]
    [Export("coreinit", "OSGetSystemTime")]
    public static void OsGetTime(Cpu c) => _Return64(c, Guest.TimeBase(c) + _CafeEpochOffsetTicks());

    [Export("coreinit", "OSGetTick")]
    [Export("coreinit", "OSGetSystemTick")]
    public static void OsGetTick(Cpu c) => c.r3 = (uint)Guest.TimeBase(c);

    private static readonly DateTime CAFE_EPOCH = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Local);
    private static readonly ulong EPOCH_OFFSET = (ulong)((DateTime.Now - CAFE_EPOCH).TotalSeconds * Guest.TIMER_HZ);
    private static ulong _CafeEpochOffsetTicks() => EPOCH_OFFSET;

    [Export("coreinit", "OSTicksToCalendarTime")]
    public static void OsTicksToCalendarTime(Cpu c)
    {
        var ticks = (long)Combine(ShiftLeft((ulong)c.r3, WORD_BITS), c.r4);
        var t = CAFE_EPOCH.AddTicks((long)((Int128)ticks * TimeSpan.TicksPerSecond / Guest.TIMER_HZ));
        var o = c.r5;
        M.W32(o + SECOND, (uint)t.Second);
        M.W32(o + MINUTE, (uint)t.Minute);
        M.W32(o + HOUR, (uint)t.Hour);
        M.W32(o + DAY, (uint)t.Day);
        M.W32(o + MONTH, (uint)(t.Month - 1));
        M.W32(o + YEAR, (uint)t.Year);
        M.W32(o + WEEKDAY, (uint)t.DayOfWeek);
        M.W32(o + YEAR_DAY, (uint)(t.DayOfYear - 1));
        M.W32(o + MILLISECOND, (uint)t.Millisecond);
        M.W32(o + MICROSECOND, (uint)(t.Ticks / TICKS_PER_US % US_PER_MS));
    }

    [Export("coreinit", "OSGetSystemInfo")]
    public static void OsGetSystemInfo(Cpu c) => c.r3 = _systemInfo;

    [Export("coreinit", "OSIsDebuggerPresent")]
    [Export("coreinit", "OSIsDebuggerInitialized")]
    [Export("coreinit", "OSDriver_Register")]
    [Export("coreinit", "__OSReadRegister32Ex")]
    [Export("coreinit", "OSReadRegister16")]
    [Export("coreinit", "__OSWriteRegister32Ex")]
    [Export("coreinit", "OSWriteRegister16")]
    [Export("coreinit", "OSDynLoad_SetAllocator")]
    public static void Zero(Cpu c) => c.r3 = NO_RESULT;

    [Export("coreinit", "bspGetHardwareVersion")]
    public static void BspGetHardwareVersion(Cpu c)
    {
        M.W32(c.r3, TITLE_VERSION);
        c.r3 = NO_RESULT;
    }

    [Export("coreinit", "OSReport")]
    public static void OsReport(Cpu c) => Log.Write(REPORT_PREFIX + Printf.Format(c, c.r3, REPORT_ARG).TrimEnd(NEWLINE));

    [Export("coreinit", "OSConsoleWrite")]
    public static void OsConsoleWrite(Cpu c) =>
        Log.Write(CONSOLE_PREFIX + Encoding.UTF8.GetString(M.Span(c.r3, (int)c.r4)).TrimEnd(NEWLINE));

    [Export("coreinit", "OSPanic")]
    public static void OsPanic(Cpu c)
    {
        if (c is null) throw new ArgumentNullException(nameof(c));
        else throw new GuestException($"OSPanic {M.ReadCString(c.r3)}:{c.r4}: {Printf.Format(c, c.r5, PANIC_ARG)}", c);
    }

    [Export("coreinit", "OSFatal")]
    public static void OsFatal(Cpu c)
    {
        if (c is null) throw new ArgumentNullException(nameof(c));
        else throw new GuestException(string.Format(FATAL_LOG, M.ReadCString(c.r3)), c);
    }

    private static readonly ConcurrentDictionary<uint, string> MODULES = new();

    [Export("coreinit", "OSDynLoad_Acquire")]
    public static void OsDynLoadAcquire(Cpu c)
    {
        var name = M.ReadCString(c.r3);
        if (name.EndsWith(EXTENSION, StringComparison.OrdinalIgnoreCase)) name = name[..^EXTENSION_SIZE];
        var handle = SystemHeap.Alloc(MODULE_BYTES);
        MODULES[handle] = name;
        M.W32(c.r4, handle);
        Log.Write(string.Format(ACQUIRE_LOG, name, handle));
        c.r3 = NO_RESULT;
    }

    [Export("coreinit", "OSDynLoad_FindExport")]
    public static void OsDynLoadFindExport(Cpu c)
    {
        var lib = MODULES.TryGetValue(c.r3, out var n) ? n : UNKNOWN_MODULE;
        var name = M.ReadCString(c.r5);
        var full = string.Format(EXPORT_NAME, lib, name);
        if (c.r4 != 0)
        {
            Log.Write(string.Format(DATA_LOG, full));
            c.r3 = UNSUPPORTED_DATA;
            return;
        }

        M.W32(c.r6, Hle.ThunkAddress(full));
        const string missing = "[dynload] {0} (not implemented yet)";
        if (!Hle.IsImplemented(full)) Log.Write(string.Format(missing, full));
        c.r3 = NO_RESULT;
    }
}
