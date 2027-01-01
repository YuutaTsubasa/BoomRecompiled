using static BitHelper;
using System.Threading;

namespace Boom.Ctr;

public static unsafe class Guest
{
    private sealed class Ring { public readonly (uint F, uint R0, uint R1, uint Sp, uint Lr)[] E = new (uint, uint, uint, uint, uint)[TRACE_SIZE]; public int At; }
    internal const ulong CRYSTAL_ID = 0x0004000000127500;
    internal const ulong CRYSTAL_EU_ID = 0x000400000012C200;
    private const uint CRYSTAL_INTRO = 0x2F71B4u;
    private const uint CRYSTAL_CALLER = 0x2F7174u;
    internal const ulong FIRE_ID = 0x0004000000161300;
    internal const ulong FIRE_EU_ID = 0x0004000000164700;
    private const uint FIRE_INTRO = 0x3472CCu;
    private const uint FIRE_CALLER = 0x347294u;
    private const uint NO_TARGET = 0u;
    private const int DISABLED = 0;
    private const int HEAP_BYTES = 0x04000000;
    private const int ALIGNMENT_MASK = 3;
    private const int WORLD_BYTES = 16;
    private const int TIMERS_OFFSET = 12;
    private const int TIMER_BYTES = 8;
    private const int STATE_AGE = 4;
    private const float LOGO_EXPIRY_SECONDS = 4.1f;
    private const string LOGO_SKIPPED = "[menu] skipped logo hold";
    private const int THUMB_FLAG = 1;
    private const string MISSING_LOG = "missing.txt";
    private const int TRACE_LIMIT = 400;
    private const string UNWIND = "unwind";
    private const string CONTINUE = "continue";
    private const string RETURN_TRACE = "[return] expected {0:X8} got {1:X8} depth {2} sp {3:X8} -> {4}";
    private const string ANONYMOUS_THREAD = "?";
    private const string TRACE_LINE = "{0:X8} r0={1:X8} r1={2:X8} sp={3:X8} lr={4:X8}";
    private const char DRIVE_SEPARATOR = ':';
    private const char SAFE_SEPARATOR = '_';
    private const string TRACE_PATH = "trace_{0}.txt";
    private const string UNDEFINED_INSTRUCTION = "Unsupported instruction 0x{0:X8} at 0x{1:X8}: {2}";
    private const string BREAKPOINT = "bkpt at 0x{0:X8}";
    private const uint THUMB_BIT = 1u;
    private static uint[] _addresses = [];
    private static delegate*<Cpu, void>[] _entries = [];
    public static Action<Cpu, uint>? SvcHandler;

    public static void SetFunctions(uint[] addresses, delegate*<Cpu, void>[] entries)
    {
        _addresses = addresses;
        _entries = entries;
    }

    private static uint _introCase, _introCaller;

    internal static void ConfigureIntro(ulong programId)
    {
        (_introCase, _introCaller) = programId switch
        {
            CRYSTAL_ID or CRYSTAL_EU_ID => (CRYSTAL_INTRO, CRYSTAL_CALLER),
            FIRE_ID or FIRE_EU_ID => (FIRE_INTRO, FIRE_CALLER),
            _ => (NO_TARGET, NO_TARGET)
        };
    }

    private static void _SkipLogoHold(uint world)
    {
        _introCase = DISABLED;

        static bool InHeap(uint address, uint length) =>
            address >= Runtime.HEAP_BASE && address <= Runtime.HEAP_BASE + HEAP_BYTES - length &&
            !HasAny(address, ALIGNMENT_MASK) && M.Region(address).Size != 0 && M.Region(address + length - 1).Size != 0;
        if (!InHeap(world, WORLD_BYTES)) return;

        var timers = M.R32(world + TIMERS_OFFSET);
        if (!InHeap(timers, TIMER_BYTES) || M.R32(timers) != 0 || M.R32(timers + STATE_AGE) != 0) return;

        M.W32(timers + STATE_AGE, BitConverter.SingleToUInt32Bits(LOGO_EXPIRY_SECONDS));
        Runtime.Log(LOGO_SKIPPED);
    }

    public static void Dispatch(Cpu c, uint target)
    {
        if (target == _introCase && target != 0 && c.R14 == _introCaller && MenuStartup.Waiting)
            _SkipLogoHold(c.R4);
        CrystalObserver.Current?.Observe(c, target);
        FireObserver.Current?.Observe(c, target);
        target = MovieSkip.Current.Route(target);
        var i = Array.BinarySearch(_addresses, target);
        if (i < 0 && !HasAny(target, THUMB_FLAG)) i = Array.BinarySearch(_addresses, Combine(target, THUMB_FLAG));
        if (i < 0)
        {
            lock (typeof(Guest)) File.AppendAllText(MISSING_LOG, $"{target:X8}{Environment.NewLine}");
            throw new GuestException($"Dispatch to unknown address 0x{target:X8} (lr 0x{c.R14:X8})", c);
        }

        _entries[i](c);
    }

    private static readonly bool LOG_RETURNS = Environment.GetEnvironmentVariable("BOOM_RETURN_LOG") == "1";
    private static int _returnsLogged;

    public static bool Unwind(Cpu c, uint expected)
    {
        var outer = c.OuterFrameExpects(c.Npc);
        if (LOG_RETURNS && Interlocked.Increment(ref _returnsLogged) <= TRACE_LIMIT)
            Runtime.Log(string.Format(RETURN_TRACE, expected, c.Npc, c.ReturnDepth, c.R13, (outer ? UNWIND : CONTINUE)));
        return outer;
    }

    public static bool Tracing;
    private const int TRACE_SIZE = 4096;
    [ThreadStatic] private static Ring? _ring;
    private static readonly List<(string Thread, Ring Ring)> RINGS = new();

    public static void Trace(Cpu c, uint function)
    {
        var r = _ring;
        if (r is null)
        {
            _ring = r = new Ring();
            lock (RINGS) RINGS.Add((Thread.CurrentThread.Name ?? ANONYMOUS_THREAD, r));
        }

        r.E[Mask(r.At++, TRACE_SIZE - 1)] = (function, c.R0, c.R1, c.R13, c.R14);
    }

    public static void WriteTraces()
    {
        lock (RINGS)
            RINGS.ForEach(entry =>
            {
                var (name, ring) = entry;
                var start = Math.Max(DISABLED, ring.At - TRACE_SIZE);
                var lines = Enumerable.Range(start, ring.At - start).Select(i =>
                {
                    var (f, r0, r1, sp, lr) = ring.E[Mask(i, TRACE_SIZE - 1)];
                    return string.Format(TRACE_LINE, f, r0, r1, sp, lr);
                });
                File.WriteAllLines(string.Format(TRACE_PATH, name.Replace(DRIVE_SEPARATOR, SAFE_SEPARATOR)), lines);
            });
    }

    public static void Svc(Cpu c, uint number)
    {
        if (SvcHandler is not { } handler) throw new GuestException($"svc 0x{number:X2} not implemented", c);

        handler(c, number);
    }

    public static Exception Undefined(Cpu c, uint address, uint word, string why) =>
        new GuestException(string.Format(UNDEFINED_INSTRUCTION, word, address, why), c);

    public static Exception Breakpoint(Cpu c, uint address) => new GuestException(string.Format(BREAKPOINT, address), c);

    public static void ClearExclusive(Cpu c) => c.Exclusive = false;
    public static void Barrier(Cpu c) => Interlocked.MemoryBarrier();
    public static void Yield(Cpu c) => Thread.Yield();
    public static void WaitForEvent(Cpu c) => Thread.Yield();
    public static void WaitForInterrupt(Cpu c) => Thread.Yield();
    public static void SendEvent(Cpu c) { }

    public static uint LoadExclusive32(Cpu c, uint a)
    {
        var v = M.R32(a);
        c.ExclusiveAddress = a; c.ExclusiveValue = v; c.Exclusive = true;
        return v;
    }

    public static uint StoreExclusive32(Cpu c, uint a, uint v)
    {
        var ok = c.Exclusive && c.ExclusiveAddress == a &&
                 Interlocked.CompareExchange(ref *M.Pointer32(a), v, c.ExclusiveValue) == c.ExclusiveValue;
        c.Exclusive = false;
        return ok ? NO_TARGET : THUMB_BIT;
    }

    private static readonly object NARROW_GATE = new();

    public static uint LoadExclusive8(Cpu c, uint a) { c.ExclusiveAddress = a; c.Exclusive = true; c.ExclusiveValue = M.R8(a); return c.ExclusiveValue; }
    public static uint LoadExclusive16(Cpu c, uint a) { c.ExclusiveAddress = a; c.Exclusive = true; c.ExclusiveValue = M.R16(a); return c.ExclusiveValue; }

    public static ulong LoadExclusive64(Cpu c, uint a)
    {
        c.ExclusiveAddress = a; c.Exclusive = true;
        var v = M.R64(a);
        c.ExclusiveValue = (uint)v;
        return v;
    }

    public static uint StoreExclusive8(Cpu c, uint a, byte v) => _StoreNarrow(c, a, () =>
    {
        if (M.R8(a) != c.ExclusiveValue) return false;

        M.W8(a, v); return true;
    });
    public static uint StoreExclusive16(Cpu c, uint a, ushort v) => _StoreNarrow(c, a, () =>
    {
        if (M.R16(a) != c.ExclusiveValue) return false;

        M.W16(a, v); return true;
    });
    public static uint StoreExclusive64(Cpu c, uint a, ulong v) => _StoreNarrow(c, a, () =>
    {
        if ((uint)M.R64(a) != c.ExclusiveValue) return false;

        M.W64(a, v); return true;
    });

    private static uint _StoreNarrow(Cpu c, uint a, Func<bool> store)
    {
        var ok = false;
        if (c.Exclusive && c.ExclusiveAddress == a) lock (NARROW_GATE) ok = store();
        c.Exclusive = false;
        return ok ? NO_TARGET : THUMB_BIT;
    }
}

public sealed class GuestException(string message, Cpu? cpu = null) : Exception(message)
{
    public Cpu? Cpu { get; } = cpu;
}
