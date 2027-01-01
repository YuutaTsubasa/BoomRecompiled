using static BitHelper;
using System.Reflection;

namespace Boom.Wiiu;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class ExportAttribute(string library, string name) : Attribute
{
    public string Library { get; } = library;
    public string Name { get; } = name;
}

public static class Hle
{
    private const string IMPORT_NAME = "{0}.{1}";
    private const string TRACE_CALL = "[hle] {0}(0x{1:X}, 0x{2:X}, 0x{3:X}, 0x{4:X}) lr=0x{5:X8} {6}";
    private const string HEAP_FAILURE = "[ghs-heap] broken {0} {1} (lr 0x{2:X8}) on {3}: node #{4} = 0x{5:X8}, stored at 0x{6:X8} (block size 0x{7:X})";
    private const string THREAD_HEADER = "[ghs-heap]   {0}:";
    private const string RECENT_CALL = "[ghs-heap]     {0}(0x{1:X}, 0x{2:X}, 0x{3:X}) lr=0x{4:X8}";
    private const string UNKNOWN_IMPORT = "[hle] UNIMPLEMENTED {0} (lr 0x{1:X8}) -> returning 0";

    private const string TRACE_OPTION = "--trace-thread", BEFORE = "before", AFTER = "after";
    private const int NOT_IMPLEMENTED = 0, THUNK_BYTES = 8, HISTORY_MASK = 15, SENTINEL_OFFSET = 0x20;
    private const int ROVER_OFFSET = 0x10, MAX_NODES = 200000, ALIGNMENT_MASK = 3, MEM2_END = 0x50000000;
    private const int MEM2_START = 0x10000000, BROKEN = 1, SIZE_OFFSET = 4, LIVE_WINDOW = 2000;
    private const int HISTORY_LENGTH = 16;

    private static Action<Cpu>[] _handlers = [];
    private static string[] _names = [];
    private static readonly Dictionary<uint, int> IMPORT_ADDRESSES = new();
    private static readonly Dictionary<string, Action<Cpu>> KNOWN = new();
    private static readonly HashSet<string> WARNED = new();
    public static bool TraceImports;
    public static readonly string? TRACE_THREAD = _TraceThreadArg();
    private static string? _TraceThreadArg() { var a = GameLaunch.Arguments; var i = Array.IndexOf(a, TRACE_OPTION); return i >= 0 ? a[i + 1] : null; }

    public static void Bind(string[] importNames)
    {
        typeof(Hle).Assembly.GetTypes().SelectMany(type => type.GetMethods(StaticMethods()))
            .SelectMany(method => method.GetCustomAttributes<ExportAttribute>().Select(export => (method, export)))
            .ToList().ForEach(pair =>
            {
                var (method, export) = pair;
                KNOWN[string.Format(IMPORT_NAME, export.Library, export.Name)] = method.CreateDelegate<Action<Cpu>>();
            });

        _names = importNames;
        _handlers = importNames.Select(_Handler).ToArray();
    }

    private static Action<Cpu> _Handler(string name) =>
        KNOWN.TryGetValue(name, out var handler) ? handler : c => _Unimplemented(c, name);

    public static int IdFor(string fullName)
    {
        var i = Array.IndexOf(_names, fullName);
        if (i >= 0) return i;

        lock (KNOWN)
        {
            Array.Resize(ref _names, _names.Length + 1);
            Array.Resize(ref _handlers, _handlers.Length + 1);
            i = _names.Length - 1;
            _names[i] = fullName;
            _handlers[i] = _Handler(fullName);
            return i;
        }
    }

    public static uint ThunkAddress(string fullName) => Guest.THUNK_BASE + (uint)IdFor(fullName) * THUNK_BYTES;

    public static void RegisterImportAddress(uint address, string fullName) => IMPORT_ADDRESSES[address] = IdFor(fullName);

    public static bool TryImportAddress(uint address, out int id) => IMPORT_ADDRESSES.TryGetValue(address, out id);

    public static bool IsImplemented(string fullName) => KNOWN.ContainsKey(fullName);

    public static void Import(Cpu c, int id)
    {
        Threads.CheckExit();
        MenuStartup.WaitIfParked();
        if (TraceImports || (TRACE_THREAD is not null && Threads.TryCurrent?.Name?.Contains(TRACE_THREAD) == true)) Log.Write(string.Format(TRACE_CALL, _names[id], c.r3, c.r4, c.r5, c.r6, c.lr, Threads.TryCurrent?.Name));
        if (Threads.TryCurrent is { } t)
        {
            t.LastImport = id; t.LastLr = c.lr; t.LastR3 = c.r3; t.LastR4 = c.r4; t.LastTicks = Environment.TickCount64;
            if (HeapCheck != 0) t.Recent[Mask(t.RecentNext++, HISTORY_MASK)] = (id, c.lr, c.r3, c.r4, c.r5);
        }

        if (HeapCheck != 0) _CheckGhsHeap(c, id, BEFORE);
        var handler = _handlers[id];
        if (SemaphorePoll.ENABLED && c.SemaphorePoll.Expected != SemaphorePoll.Step.Idle)
        {
            c.SemaphorePoll.BeforeImport(_PollStep(handler));
        }

        handler(c);
        if (HeapCheck == 0) return;

        _CheckGhsHeap(c, id, AFTER);
    }

    private static SemaphorePoll.Step _PollStep(Action<Cpu> handler)
    {
        if (handler == Coreinit.OsGetTick) return SemaphorePoll.Step.Tick;

        if (handler == Coreinit.OsGetSystemInfo) return SemaphorePoll.Step.SystemInfo;

        if (handler == Coreinit.OsSleepTicks) return SemaphorePoll.Step.Sleep;

        return handler == Coreinit.OsTryWaitSemaphore ? SemaphorePoll.Step.Retry : SemaphorePoll.Step.Idle;
    }

    public static uint HeapCheck;
    private static int _heapBroken;

    private static void _CheckGhsHeap(Cpu c, int id, string when)
    {
        if (_heapBroken != 0) return;

        var sentinel = HeapCheck + SENTINEL_OFFSET;
        if (M.R32(HeapCheck + ROVER_OFFSET) == 0) return;

        var n = M.R32(sentinel);
        var prev = sentinel;
        var invalid = Enumerable.Range(0, MAX_NODES).TakeWhile(_ => n != sentinel)
            .FirstOrDefault(_ =>
            {
                if (n < MEM2_START || n >= MEM2_END || HasAny(n, ALIGNMENT_MASK)) return true;

                prev = n;
                n = M.R32(n);
                return false;
            }, MAX_NODES);
        if (invalid == MAX_NODES || Interlocked.Exchange(ref _heapBroken, BROKEN) != 0) return;

        Log.Write(string.Format(HEAP_FAILURE, when, _names[id], c.lr, Threads.TryCurrent?.Name, invalid, n, prev, M.R32(prev - SIZE_OFFSET)));
        Threads.Live.Where(t => Environment.TickCount64 - t.LastTicks < LIVE_WINDOW).ToList().ForEach(_RecentCalls);
    }

    private static void _RecentCalls(Threads.GuestThread t)
    {
        Log.Write(string.Format(THREAD_HEADER, t.Name));
        Enumerable.Range(0, HISTORY_LENGTH).ToList().ForEach(k =>
        {
            var (rid, lr, r3, r4, r5) = t.Recent[Mask(t.RecentNext + k, HISTORY_MASK)];
            if (lr == 0) return;

            Log.Write(string.Format(RECENT_CALL, _names[rid], r3, r4, r5, lr));
        });
    }

    public static string NameOf(int id) => _names[id];

    private static void _Unimplemented(Cpu c, string name)
    {
        lock (WARNED)
        {
            if (WARNED.Add(name)) Log.Write(string.Format(UNKNOWN_IMPORT, name, c.lr));
        }

        c.r3 = NOT_IMPLEMENTED;
    }
}

public static class Log
{
    private static readonly object GATE = new();
    public static TextWriter? File;

    public static void Write(string line)
    {
        lock (GATE)
        {
            Console.WriteLine(line);
            File?.WriteLine(line);
            File?.Flush();
        }
    }
}
