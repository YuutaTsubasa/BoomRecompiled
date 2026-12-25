using static BitHelper;
using System.Diagnostics;

namespace Boom.Ctr;

public static partial class Kernel
{
    private sealed class ThreadExit : Exception;

    private sealed class ArbiterWaiter { public uint Address; public KThread Thread = null!; public long Order; public bool Woken; }
    private const int FIRST_HANDLE = 0x100;
    private const int INITIAL_COUNT = 1;
    private const int HEAP_LIMIT = 0x10000000;
    private const int LINEAR_BYTES = 0x01000000;
    private const uint CURRENT_THREAD = 0xFFFF8000;
    private const string SNAPSHOT_OPTION = "BOOM_SNAPSHOT";
    private const string INTERVAL_OPTION = "BOOM_SNAPSHOT_EVERY";
    private const int EMPTY = 0;
    private const int SNAPSHOT_DELAY = 1000;
    private const string SNAPSHOT_TRACE = "[snapshot] app core: {0}";
    private const string OWNER_TRACE = "[snapshot] owner state: {0}";
    private const string THREAD_TRACE = "[snapshot] thread {0}: {1}";
    private const int MAIN_PRIORITY = 0x30;
    private const string MAIN_THREAD = "main";
    private const int TLS_STRIDE = 0x200;
    private const int HOST_STACK_MIB = 64;
    private const int MIB_SHIFT = 20;
    private const string THREAD_NAME = "guest:{0}";
    private const string RETURN_TRACE = "[thread] {0} returned";
    private const string FATAL_THREAD = "[fatal] thread {0}: {1}";
    private const string FATAL_ERROR = "[fatal] {0}";
    private const string DUMP_OPTION = "BOOM_DUMP";
    private const string ENABLED = "1";
    private const int FATAL_EXIT = 3;
    private const int MEM_COMMIT = 3, MEM_FREE = 1, MEM_MAP = 4;
    private const int PROCESS_PRIVATE = 2, LINEAR_TRANSLATION = 20;
    private const int WAIT_LESS = 1, DECREMENT = 2, WAIT_TIMED = 3, DECREMENT_TIMED = 4;
    private const int NO_INDEX = -1;
    private const string SVC_TRACE = "[svc] 0x{0:X2} r0={1:X8} r1={2:X8} r2={3:X8} r3={4:X8} lr={5:X8}";
    private const int CONTROL_MEMORY = 0x01;
    private const int QUERY_MEMORY = 0x02;
    private const int EXIT_PROCESS = 0x03;
    private const string EXIT_TRACE = "[svc] ExitProcess";
    private const int CREATE_THREAD = 0x08;
    private const int EXIT_THREAD = 0x09;
    private const int SLEEP_THREAD = 0x0A;
    private const int GET_PRIORITY = 0x0B;
    private const int SET_PRIORITY = 0x0C;
    private const int GET_AFFINITY = 0x0D;
    private const int SET_AFFINITY = 0x0E;
    private const int GET_IDEAL_PROCESSOR = 0x0F;
    private const int SET_IDEAL_PROCESSOR = 0x10;
    private const int GET_PROCESSOR = 0x11;
    private const int RUN = 0x12;
    private const int CREATE_MUTEX = 0x13;
    private const int RELEASE_MUTEX = 0x14;
    private const int CREATE_SEMAPHORE = 0x15;
    private const int RELEASE_SEMAPHORE = 0x16;
    private const int CREATE_EVENT = 0x17;
    private const string EVENT_NAME = "event from lr 0x{0:X} thread {1}";
    private const int SIGNAL_EVENT = 0x18;
    private const int CLEAR_EVENT = 0x19;
    private const int CREATE_TIMER = 0x1A;
    private const int SET_TIMER = 0x1B;
    private const int CANCEL_TIMER = 0x1C;
    private const int CLEAR_TIMER = 0x1D;
    private const int CREATE_MEMORY_BLOCK = 0x1E;
    private const int MAP_MEMORY_BLOCK = 0x1F;
    private const int UNMAP_MEMORY_BLOCK = 0x20;
    private const int CREATE_ARBITER = 0x21;
    private const int ARBITRATE_ADDRESS = 0x22;
    private const int CLOSE_HANDLE = 0x23;
    private const int WAIT_SINGLE = 0x24;
    private const int WAIT_MULTIPLE = 0x25;
    private const int DUPLICATE_HANDLE = 0x27;
    private const int GET_TICK = 0x28;
    private const int WORD_BITS = 32;
    private const int GET_SYSTEM_INFO = 0x2A;
    private const int GET_PROCESS_INFO = 0x2B;
    private const int CONNECT_TO_PORT = 0x2D;
    private const int SEND_SYNC_REQUEST = 0x32;
    private const int GET_PROCESS_ID = 0x35;
    private const int GET_THREAD_ID = 0x37;
    private const int GET_RESOURCE_LIMIT = 0x38;
    private const int GET_LIMIT_VALUES = 0x39;
    private const int GET_CURRENT_VALUES = 0x3A;
    private const int BREAK = 0x3C;
    private const int OUTPUT_DEBUG_STRING = 0x3D;
    private const string DEBUG_TRACE = "[debug] {0}";
    private const int OP_MASK = 0xFF;
    private const int LINEAR_FLAG = 0x10000;
    private const int PAGE_MASK = 0xFFF;
    private const uint PAGE_OFFSET = 0xFFFu;
    private const string LINEAR_LABEL = " (linear)";
    private const string COMMIT_TRACE = "[mem] commit 0x{0:X8}+0x{1:X}{2}";
    private const int WORD_BYTES = 4;
    private const string MAP_TRACE = "[mem] map 0x{0:X8} <- 0x{1:X8}+0x{2:X}";
    private const int UNMAP = 5;
    private const int PROTECT = 6;
    private const uint NULL_ADDRESS = 0u;
    private const uint PRIVATE_STATE = 3u;
    private const uint SHARED_STATE = 5u;
    private const string ALIAS_TRACE = "[mem] block {0} at 0x{1:X8} mapped again at 0x{2:X8} (aliasing not supported)";
    private const string SHARED_TRACE = "[mem] shared memory {0} at 0x{1:X8}+0x{2:X}";
    private const int THREAD_RESOURCE = 2;
    private const int PHYSICAL_BASE = 0x20000000;
    private const uint PRIORITY_LIMIT = 0x18u;
    private const uint MEMORY_CAPACITY = 0x4000000u;
    private const uint THREAD_LIMIT = 32u;
    private const uint ACTIVE_THREADS = 4u;
    private const uint OTHER_LIMIT = 0x100u;
    private const int DOUBLEWORD_BYTES = 8;
    private const uint FULL_ACCESS = 7u;
    private const string CREATE_TRACE = "[thread] create {0} entry 0x{1:X} prio 0x{2:X} core {3}";
    private const int ROUND_NANOS = 999_999;
    private const int NANOS_PER_MS = 1_000_000;
    private const int MAX_WAIT_MS = 100;
    private const string WAIT_ALL = " all";
    private const string SEPARATOR = ", ";
    private const string OBJECT_NAME = "{0} {1}";
    private const string WAIT_DESCRIPTION = "WaitSynchronization{0} [{1}] lr 0x{2:X8}";
    private const int WAKE_INTERVAL_MS = 50;
    private const string ARBITRATION_TRACE = "ArbitrateAddress wait 0x{0:X8} (value {1} < {2}) lr 0x{3:X8}";
    private const int PORT_NAME_BYTES = 12;
    private const string PORT_TRACE = "[ipc] ConnectToPort({0})";
    private const string ERROR_PORT = "err:f";
    private const string SERVICE_PORT = "srv:";
    private const int COMMAND_OFFSET = 0x80;
    public static readonly object SCHED = new();
    private static readonly Dictionary<uint, KObject> HANDLES = new();
    private static uint _nextHandle = FIRST_HANDLE;
    private static uint _nextThreadId = INITIAL_COUNT;
    public static uint Committed;

    private static uint _heapNext = Runtime.HEAP_BASE, _linearNext = Runtime.LINEAR_HEAP_BASE, _mapNext = HEAP_LIMIT - LINEAR_BYTES;
    private static uint _tlsNext;
    [ThreadStatic] private static KThread? _current;
    public static KThread Current => _current!;
    private static readonly Stopwatch CLOCK = Stopwatch.StartNew();
    public const ulong TICKS_PER_SECOND = 268111856;

    public static ulong Ticks => (ulong)((CLOCK.ElapsedTicks - MenuStartup.PausedTicks) *
        ((double)TICKS_PER_SECOND / Stopwatch.Frequency));

    public static uint Add(KObject o)
    {
        lock (SCHED)
        {
            var h = _nextHandle++;
            HANDLES[h] = o;
            return h;
        }
    }

    public static T? Get<T>(uint handle) where T : KObject
    {
        if (handle == CURRENT_THREAD) return _current as T;

        lock (SCHED) return HANDLES.TryGetValue(handle, out var o) ? o as T : null;
    }

    public const uint OK = 0, TIMEOUT = 0x09401BFE, INVALID_HANDLE = 0xD8E007F7, NOT_FOUND = 0xD88007FA;

    public static KThread StartMain(uint entry, uint stackTop)
    {
        if (int.TryParse(Environment.GetEnvironmentVariable(SNAPSHOT_OPTION), out var at))
            new Thread(() => _Snapshot(at)) { IsBackground = true }.Start();

        var t = _NewThread(entry, EMPTY, stackTop, MAIN_PRIORITY);
        t.Name = MAIN_THREAD;
        return t;
    }

    private static void _Snapshot(int delay)
    {
        var repeat = int.TryParse(Environment.GetEnvironmentVariable(INTERVAL_OPTION), out var interval) && interval > 0;
        Thread.Sleep(delay * SNAPSHOT_DELAY);
        EventPump.RunUntil(() =>
        {
            Runtime.Log(string.Format(SNAPSHOT_TRACE, AppCore.Describe()));
            if (AppCore.Owner is { } owner) Runtime.Log(string.Format(OWNER_TRACE, owner.Cpu.Dump()));
            WAITS.OrderBy(k => k.Key).ToList().ForEach(pair => Runtime.Log(string.Format(THREAD_TRACE, pair.Key, pair.Value)));
            if (Guest.Tracing) Guest.WriteTraces();
            if (!repeat) return true;

            Thread.Sleep(interval * SNAPSHOT_DELAY);
            return false;
        });
    }

    private static KThread _NewThread(uint entry, uint arg, uint stackTop, int priority)
    {
        var t = new KThread { Id = _nextThreadId++, Priority = priority };
        lock (SCHED)
        {
            t.Cpu.Tls = Runtime.TLS_BASE + TLS_STRIDE * _tlsNext++;
        }

        t.Cpu.R0 = arg;
        t.Cpu.R13 = stackTop;
        t.Host = new Thread(() => _Run(t, entry), ShiftLeft(HOST_STACK_MIB, MIB_SHIFT)) { Name = string.Format(THREAD_NAME, t.Id), IsBackground = true };
        return t;
    }

    private static void _Run(KThread t, uint entry)
    {
        _current = t;
        AppCore.Acquire(t);
        try
        {
            Guest.Dispatch(t.Cpu, entry);
            if (t.Cpu.Npc != 0)
                EventPump.RunUntil(() =>
                {
                    Guest.Dispatch(t.Cpu, t.Cpu.Npc);
                    return t.Cpu.Npc == 0;
                });

            Runtime.Log(string.Format(RETURN_TRACE, t.Id));
        }
        catch (ThreadExit) { }
        catch (Exception e)
        {
            Runtime.Log(string.Format(FATAL_THREAD, t.Id, e.Message));
            Runtime.Log(string.Format(FATAL_ERROR, ((e as GuestException)?.Cpu ?? t.Cpu).Dump()));
            Runtime.Log(e.StackTrace ?? string.Empty);
            if (Environment.GetEnvironmentVariable(DUMP_OPTION) == ENABLED) M.DumpRegions();
            if (Guest.Tracing) Guest.WriteTraces();
            Runtime.Exit(FATAL_EXIT);
        }

        AppCore.Release(t);
        lock (SCHED) { t.Done = true; Monitor.PulseAll(SCHED); }
    }

    public static void Svc(Cpu c, uint number)
    {
        if (Runtime.Exiting) throw new ThreadExit();

        MenuStartup.WaitIfParked();
        if (Runtime.TRACE_SVC) Runtime.Log(string.Format(SVC_TRACE, number, c.R0, c.R1, c.R2, c.R3, c.R14));
        switch (number)
        {
            case CONTROL_MEMORY: _ControlMemory(c); break;
            case QUERY_MEMORY: _QueryMemory(c); break;
            case EXIT_PROCESS: Runtime.Log(EXIT_TRACE); Runtime.Exit(EMPTY); throw new ThreadExit();
            case CREATE_THREAD: _CreateThread(c); break;
            case EXIT_THREAD: throw new ThreadExit();
            case SLEEP_THREAD: _SleepThread(c); break;
            case GET_PRIORITY: c.R1 = (uint)Current.Priority; c.R0 = OK; break;
            case SET_PRIORITY: if (Get<KThread>(c.R0) is { } st) st.Priority = (int)c.R1; c.R0 = OK; break;
            case GET_AFFINITY or SET_AFFINITY or GET_IDEAL_PROCESSOR or SET_IDEAL_PROCESSOR: c.R0 = OK; break;
            case GET_PROCESSOR: c.R0 = EMPTY; break;
            case RUN: c.R0 = OK; break;
            case CREATE_MUTEX: _CreateMutex(c); break;
            case RELEASE_MUTEX: _ReleaseMutex(c); break;
            case CREATE_SEMAPHORE: c.R1 = Add(new KSemaphore((int)c.R1, (int)c.R2)); c.R0 = OK; break;
            case RELEASE_SEMAPHORE: _ReleaseSemaphore(c); break;
            case CREATE_EVENT: c.R1 = Add(new KEvent((int)c.R1) { Name = string.Format(EVENT_NAME, c.R14, Current.Id) }); c.R0 = OK; break;
            case SIGNAL_EVENT: Get<KEvent>(c.R0)?.Signal(); c.R0 = OK; break;
            case CLEAR_EVENT: if (Get<KEvent>(c.R0) is { } ce) lock (SCHED) ce.Signaled = false; c.R0 = OK; break;
            case CREATE_TIMER: c.R1 = Add(new KTimer((int)c.R1)); c.R0 = OK; break;
            case SET_TIMER: _SetTimer(c); break;
            case CANCEL_TIMER: _CancelTimer(c); break;
            case CLEAR_TIMER: if (Get<KTimer>(c.R0) is { } clt) lock (SCHED) clt.Signaled = false; c.R0 = OK; break;
            case CREATE_MEMORY_BLOCK: _CreateMemoryBlock(c); break;
            case MAP_MEMORY_BLOCK: _MapMemoryBlock(c); break;
            case UNMAP_MEMORY_BLOCK: c.R0 = OK; break;
            case CREATE_ARBITER: c.R1 = Add(new KArbiter()); c.R0 = OK; break;
            case ARBITRATE_ADDRESS: _ArbitrateAddress(c); break;
            case CLOSE_HANDLE: lock (SCHED) HANDLES.Remove(c.R0); c.R0 = OK; break;
            case WAIT_SINGLE: WaitSynchronization(c, [c.R0], false, _Timeout64(c.R2, c.R3), out _); break;
            case WAIT_MULTIPLE: _WaitSynchronizationN(c); break;
            case DUPLICATE_HANDLE: _Duplicate(c); break;
            case GET_TICK: { var t = Ticks; c.R0 = (uint)t; c.R1 = (uint)ShiftRight(t, WORD_BITS); break; }
            case GET_SYSTEM_INFO: c.R1 = EMPTY; c.R2 = EMPTY; c.R0 = OK; break;
            case GET_PROCESS_INFO: _GetProcessInfo(c); break;
            case CONNECT_TO_PORT: _ConnectToPort(c); break;
            case SEND_SYNC_REQUEST: _SendSyncRequest(c); break;
            case GET_PROCESS_ID: c.R1 = MAIN_PRIORITY; c.R0 = OK; break;
            case GET_THREAD_ID: c.R1 = (c.R1 == CURRENT_THREAD ? Current : Get<KThread>(c.R1))?.Id ?? EMPTY; c.R0 = OK; break;
            case GET_RESOURCE_LIMIT: c.R1 = Add(new KResourceLimit()); c.R0 = OK; break;
            case GET_LIMIT_VALUES: _ResourceLimitValues(c, limit: true); break;
            case GET_CURRENT_VALUES: _ResourceLimitValues(c, limit: false); break;
            case BREAK: throw new GuestException($"svcBreak(0x{c.R0:X})", c);
            case OUTPUT_DEBUG_STRING: Runtime.Log(string.Format(DEBUG_TRACE, _ReadString(c.R0, (int)c.R1))); c.R0 = OK; break;
            default: throw new GuestException($"svc 0x{number:X2} not implemented yet", c);
        }

        if (Runtime.Exiting) throw new ThreadExit();

        if (_current is not { Reacquire: true } me) return;

        AppCore.Acquire(me);
    }

    private static void _Duplicate(Cpu c)
    {
        var source = c.R1 == CURRENT_THREAD ? Current : Get<KObject>(c.R1);
        c.R1 = source is null ? EMPTY : Add(source);
        c.R0 = OK;
    }

    private static void _CreateMutex(Cpu c)
    {
        var mutex = new KMutex();
        if (c.R1 != 0) { mutex.Owner = Current; mutex.Count = INITIAL_COUNT; }

        c.R1 = Add(mutex);
        c.R0 = OK;
    }

    private static void _CancelTimer(Cpu c)
    {
        if (Get<KTimer>(c.R0) is { } timer)
        {
            timer.Host?.Dispose();
            timer.Host = null;
        }

        c.R0 = OK;
    }

    public static void Preempt()
    {
        if (_current is not { AppCore: true } me || !AppCore.Outranked(me)) return;

        AppCore.Release(me);
        AppCore.Acquire(me);
    }

    private static string _ReadString(uint p, int len) => System.Text.Encoding.UTF8.GetString(M.Span(p, len));

    private static long _Timeout64(uint lo, uint hi) => (long)Combine(ShiftLeft((ulong)hi, WORD_BITS), lo);
}
