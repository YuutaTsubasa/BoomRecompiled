using static BitHelper;
using System.Collections.Concurrent;

namespace Boom.Wiiu;

internal sealed class GuestExitException(int code) : Exception(string.Format(EXIT_MESSAGE, code))
{
    private const string EXIT_MESSAGE = "guest exit({0})";
    public int Code { get; } = code;
}

internal static class Threads
{
    public sealed class GuestThread
    {
        public uint Address;
        public uint Entry, Argc, Argv, StackTop, StackSize;
        public int Priority;
        public uint Affinity = CORE_MASK;
        public int SuspendCount = SUSPENDED;
        public bool Started, Detached;
        public uint ExitValue;
        public string Name = string.Empty;
        public Thread? Host;
        public Cpu? Cpu;
        public readonly ManualResetEventSlim Done = new(false);
        public readonly uint[] Specific = new uint[SPECIFIC_SLOTS];
        public uint ErrnoAddress;
        public uint Deallocator, Cleanup;

        public int LastImport = -NO_IMPORT;
        public uint LastLr, LastR3, LastR4;
        public long LastTicks;

        public readonly (int Id, uint Lr, uint R3, uint R4, uint R5)[] Recent = new (int, uint, uint, uint, uint)[HISTORY_LENGTH];
        public int RecentNext;
    }

    private const int CORE_MASK = 7, SUSPENDED = 1, SPECIFIC_SLOTS = 16, NO_IMPORT = 1;
    private const int HISTORY_LENGTH = 16, LINKAGE_AREA = 0x20, S16_FORMAT = 0x70007, GQR_S16 = 5;
    private const int S8_FORMAT = 0x60006, GQR_S8 = 4, U16_FORMAT = 0x50005, GQR_U16 = 3;
    private const int U8_FORMAT = 0x40004, GQR_U8 = 2, MAIN_STACK = 0x400000, STACK_ALIGNMENT = 0x1000;
    private const int RUNNING = 0, ERRNO_BYTES = 4, MAIN_CORE = 1, CRASH_EXIT = 3, LAST_CORE = 2;
    private const int MASK_THIRD = 4, MASK_SECOND = 2, FIRST_CORE = 0, MASK_FIRST = 1;
    private const string MAIN_THREAD = "MainThread", HOST_MAIN_THREAD = "guest:MainThread";
    private const string HEADLESS = "--headless";
    private const int NORMAL_EXIT = 0;

    public const int OS_THREAD_SIZE = 0x6A0;
    private const string WATCH_ENTRY = "  {0,-36} {1}(0x{2:X}, 0x{3:X}) lr=0x{4:X8} {5:F1}s ago";
    private const string WATCH_HEADER = "[watchdog] {0}s";
    private const string RETURN_LOG = "[thread] {0} returned 0x{1:X}";
    private const string DEALLOCATOR_LOG = "[thread] {0}: deallocator 0x{1:X8}";
    private const string CRASH_LOG = "[thread] {0} (0x{1:X8}) crashed";
    private const string THREAD_NAME = "thread_{0:X8}";
    private const string HOST_NAME = "guest:{0}";

    private const int HOST_STACK_SIZE = 256 * 1024 * 1024;

    public static IEnumerable<GuestThread> Live => ALL.Values.Where(t => t.Started && !t.Done.IsSet);

    public static GuestThread? TryCurrent => _current;

    private static Timer? _watchdog;

    public static void StartWatchdog(int seconds)
    {
        var period = TimeSpan.FromSeconds(seconds);
        _watchdog = new Timer(_ =>
        {
            if (HasExited) return;

            MenuStartup.WaitIfParked();
            _WatchdogReport();
            _watchdog?.Change(period, Timeout.InfiniteTimeSpan);
        }, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _watchdog.Change(period, Timeout.InfiniteTimeSpan);
    }

    private static void _WatchdogReport()
    {
        const string noCall = "-";
        const int milliseconds = 1000;
        var now = Environment.TickCount64;
        var lines = Live.OrderBy(t => t.Name).Select(t =>
        {
            var lastCall = t.LastImport < 0 ? noCall : Hle.NameOf(t.LastImport);
            var elapsed = TimeSpan.FromMilliseconds(now - t.LastTicks).TotalSeconds;
            return string.Format(WATCH_ENTRY, t.Name, lastCall, t.LastR3, t.LastR4, t.LastLr, elapsed);
        });
        Log.Write(string.Format(WATCH_HEADER, now / milliseconds) + Environment.NewLine + string.Join(Environment.NewLine, lines));
    }

    private static readonly ConcurrentDictionary<uint, GuestThread> ALL = new();
    [ThreadStatic] private static GuestThread? _current;
    public static GuestThread Current => _current ?? throw new InvalidOperationException("Not a guest thread.");
    public static int ExitCode;
    private static readonly ManualResetEventSlim EXITED = new(false);
    public static bool HasExited => EXITED.IsSet;

    internal static void CheckExit()
    {
        if (OperatingSystem.IsIOS() && HasExited && _current != null) throw new GuestExitException(ExitCode);
    }

    internal static void Join(GuestThread thread)
    {
        if (!OperatingSystem.IsIOS()) { thread.Done.Wait(); return; }

        WaitHandle.WaitAny([thread.Done.WaitHandle, EXITED.WaitHandle]);
        CheckExit();
    }

    internal static void Sleep(TimeSpan delay)
    {
        if (OperatingSystem.IsIOS()) EXITED.Wait(delay);
        else Thread.Sleep(delay);
        CheckExit();
    }

    public static GuestThread Get(uint address) => ALL.GetOrAdd(address, a => new GuestThread { Address = a });

    private static Cpu _NewCpu(GuestThread t, int core)
    {
        var c = new Cpu
        {
            r1 = t.StackTop - LINKAGE_AREA,
            r2 = Runtime.Sda2Base,
            r13 = Runtime.SdaBase,
            Core = core,
            Thread = t.Address,
        };

        c.gqr[GQR_U8] = U8_FORMAT; c.gqr[GQR_U16] = U16_FORMAT; c.gqr[GQR_S8] = S8_FORMAT; c.gqr[GQR_S16] = S16_FORMAT;
        return c;
    }

    private static GuestThread _MainThread(uint entry)
    {
        var t = Get(SystemHeap.Alloc(OS_THREAD_SIZE));
        t.Name = MAIN_THREAD;
        t.StackSize = MAIN_STACK;
        t.StackTop = SystemHeap.Alloc(t.StackSize, STACK_ALIGNMENT) + t.StackSize;
        t.Entry = entry;
        t.Started = true;
        t.SuspendCount = RUNNING;
        t.ErrnoAddress = SystemHeap.Alloc(ERRNO_BYTES);
        return t;
    }

    internal static Cpu TitleThread()
    {
        const uint noEntryPoint = 0;
        _current = _MainThread(noEntryPoint);
        return _current.Cpu = _NewCpu(_current, MAIN_CORE);
    }

    public static int RunMain(uint entry, Action<Cpu>? prepare)
    {
        var t = _MainThread(entry);
        bool headless = GameLaunch.Arguments.Contains(HEADLESS);
        void StartMain()
        {
            if (!headless && prepare != null)
            {
                _current = t;
                t.Cpu = _NewCpu(t, MAIN_CORE);
                prepare(t.Cpu);
            }

            _Body(t, MAIN_CORE);
        }

        var host = new Thread(StartMain, HOST_STACK_SIZE) { Name = HOST_MAIN_THREAD, IsBackground = true };
        t.Host = host;
        host.Start();

        Display.Run(EXITED, headless);
        EXITED.Wait();
        return ExitCode;
    }

    private static void _Body(GuestThread t, int core)
    {
        _current = t;
        var c = _NewCpu(t, core);
        t.Cpu = c;
        try
        {
            t.ExitValue = Guest.Call(c, t.Entry, t.Argc, t.Argv);
            Log.Write(string.Format(RETURN_LOG, t.Name, t.ExitValue));

            if (t.Cleanup != 0) Guest.Call(c, t.Cleanup, t.Address, t.StackTop - t.StackSize);
            if (t.Deallocator != 0) { Log.Write(string.Format(DEALLOCATOR_LOG, t.Name, t.Deallocator)); Guest.Call(c, t.Deallocator, t.Address, t.StackTop - t.StackSize); }

            if (t.Name == MAIN_THREAD) Exit(NORMAL_EXIT);
        }
        catch (GuestExitException e)
        {
            if (!HasExited) Exit(e.Code);
        }
        catch (Exception e)
        {
            Log.Write(string.Format(CRASH_LOG, t.Name, t.Address));
            Runtime.Report(e, (e as GuestException)?.Cpu ?? c);
            Exit(CRASH_EXIT);
        }
        finally
        {
            t.Done.Set();
        }
    }

    public static void Exit(int code)
    {
        ExitCode = code;
        EXITED.Set();
    }

    public static void Create(uint thread, uint entry, uint argc, uint argv, uint stackTop, uint stackSize, int priority, uint attr)
    {

        if (ALL.TryGetValue(thread, out var old) && old.Started) ALL[thread] = new GuestThread { Address = thread };
        var t = Get(thread);
        t.Entry = entry;
        t.Argc = argc;
        t.Argv = argv;
        t.StackTop = stackTop;
        t.StackSize = stackSize;
        t.Priority = priority;
        t.Affinity = Mask(attr, CORE_MASK);
        t.SuspendCount = SUSPENDED;
        t.ErrnoAddress = SystemHeap.Alloc(ERRNO_BYTES);
        t.Name = string.Format(THREAD_NAME, thread);
    }

    public static int Resume(uint thread)
    {
        var t = Get(thread);
        lock (t)
        {
            var previous = t.SuspendCount;
            if (t.SuspendCount > 0) t.SuspendCount--;
            if (t.SuspendCount == 0 && !t.Started && t.Entry != 0)
            {
                t.Started = true;
                var core = t.Affinity switch { MASK_FIRST => FIRST_CORE, MASK_SECOND => MAIN_CORE, MASK_THIRD => LAST_CORE, _ => MAIN_CORE };
                var host = new Thread(() => _Body(t, core), HOST_STACK_SIZE) { Name = string.Format(HOST_NAME, t.Name), IsBackground = true };
                t.Host = host;
                host.Start();
            }

            return previous;
        }
    }
}
