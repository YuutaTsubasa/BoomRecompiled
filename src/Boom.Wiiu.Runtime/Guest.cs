using static BitHelper;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading;

namespace Boom.Wiiu;

public sealed class GuestLongJump(Cpu cpu) : Exception
{
    public bool Targets(Cpu current, uint? stack, uint address) =>
        ReferenceEquals(cpu, current) && stack == cpu.r1 && address == cpu.lr;
}

public static unsafe partial class Guest
{
    private const string UNSUPPORTED_INSTRUCTION = "Unsupported instruction 0x{0:X8} at 0x{1:X8}: {2}";

    private const int ARG_R10 = 7;
    private const int FLASH_RETURN_OFFSET = 0x1B0, FIRST_CALL = 1, THUNK_BYTES = 0x100000;
    private const int THUNK_STRIDE = 8, CALL_RETURN = 0, ARG_R3 = 0, ARG_R4 = 1, ARG_R5 = 2, ARG_R6 = 3;
    private const int ARG_R7 = 4, ARG_R8 = 5, ARG_R9 = 6, CONDITION_REGISTER = 0;
    private const uint CLEAR = 0u, OVERFLOW = 1u, EQUAL = 2u;

    private static FunctionIndex _functions = new([]);
    private static delegate*<Cpu, void>[] _entries = [];

    public const uint THUNK_BASE = 0xC5000000;

    public static void SetFunctions(uint[] addresses, delegate*<Cpu, void>[] entries)
    {
        _functions = new FunctionIndex(addresses);
        _entries = entries;
    }

    public static bool HasFunction(uint address) => _functions.Find(address) >= 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void InvokeCompiled(Cpu cpu, int index) => _entries[index](cpu);

    internal static uint MovieAdvance, FlashAdvance, SlotElement, ScoreDraw, HubReturn;

    public static volatile System.Collections.Concurrent.ConcurrentDictionary<uint, int>? DispatchCounts;

    public static void Dispatch(Cpu c, uint target)
    {
        Threads.CheckExit();
        if (target == MovieAdvance && target != 0 && FlashAdvance != 0 &&
            c.lr == FlashAdvance + FLASH_RETURN_OFFSET && MenuStartup.Waiting)
            Display.AdvanceBootAnimation(c);
        if (c.lr == HubReturn) Runtime.Hub?.Adjust(c, target, Runtime.Coop);
        if (c.lr == ScoreDraw) Runtime.Completion?.Center(c);
        if (target == SlotElement && target != 0) Runtime.Completion?.Format(c, Fs.SaveRoot, static size => SystemHeap.Alloc(size));
        if (DispatchCounts is { } dc) dc.AddOrUpdate(target, FIRST_CALL, (_, n) => n + 1);
        var i = _functions.Find(target);
        if (i >= 0)
        {
            _InvokeGame(c, target, i);
            return;
        }

        if (target >= THUNK_BASE && target < THUNK_BASE + THUNK_BYTES)
        {
            Hle.Import(c, (int)((target - THUNK_BASE) / THUNK_STRIDE));
            return;
        }

        if (!Hle.TryImportAddress(target, out var id))
        {
            MISSING.Add(target);
            throw new GuestException($"Dispatch to unknown address 0x{target:X8} (lr 0x{c.lr:X8})", c);
        }

        Hle.Import(c, id);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void _InvokeGame(Cpu c, uint target, int index)
    {
        if (LanPickups.REQUESTED && LanProbe.Pickups is { } pickups && _InvokeProbe(c, target, index, pickups)) return;

        if (Runtime.FrameLimit is { } limiter && limiter.Matches(c.lr, target))
        {
            _entries[index](c);
            c.r3 = limiter.Apply(c.r3, LiveOptions.Current.Native60 && PhotoCamera.GameClockRunning &&
                Runtime.Split?.AtTombTube() != true);
            return;
        }

        if (target is CraterTalk.SEQUENCE or CraterTalk.DIALOG && CraterTalk.Intercept(c, target)) return;

        if (target is LanPickups.PLACED or LanPickups.SPAWNED && LanProbe.Pickups is { } probe &&
            probe.Observe(target, c.r3, c.r4) is { } hit)
        {
            _entries[index](c);
            probe.Complete(hit);
            return;
        }

        if (PhotoCamera.Intercept(c, target, index)) return;

        _entries[index](c);
    }

    private static bool _InvokeProbe(Cpu c, uint target, int index, LanPickups pickups)
    {
        var clock = pickups.Clock;
        if (target == LanClock.ADVANCE_UI) c.f1 = clock.MenuDelta(c.lr, c.f1);
        pickups.BeforeDispatch(target, c.lr, c.r3, c.r4, c.f1);
        if (clock.Begin(target) is not { } step) return false;

        using (step) _entries[index](c);
        return true;
    }

    public static uint Call(Cpu c, uint target, params uint[] args)
    {
        var savedLr = c.lr;
        _SetArgs(c, args);
        c.lr = CALL_RETURN;
        Dispatch(c, target);
        c.lr = savedLr;
        return c.r3;
    }

    private static void _SetArgs(Cpu c, ReadOnlySpan<uint> args)
    {
        if (args.Length <= ARG_R3) return;

        c.r3 = args[ARG_R3];
        if (args.Length <= ARG_R4) return;

        c.r4 = args[ARG_R4];
        if (args.Length <= ARG_R5) return;

        c.r5 = args[ARG_R5];
        if (args.Length <= ARG_R6) return;

        c.r6 = args[ARG_R6];
        if (args.Length <= ARG_R7) return;

        c.r7 = args[ARG_R7];
        if (args.Length <= ARG_R8) return;

        c.r8 = args[ARG_R8];
        if (args.Length <= ARG_R9) return;

        c.r9 = args[ARG_R9];
        if (args.Length <= ARG_R10) return;

        c.r10 = args[ARG_R10];
    }

    public static readonly System.Collections.Concurrent.ConcurrentBag<uint> MISSING = new();

    public static Exception Undefined(Cpu c, uint address, uint word, string why) =>
        new GuestException(string.Format(UNSUPPORTED_INSTRUCTION, word, address, why), c);

    public static void Syscall(Cpu c)
    {
        if (c is null) throw new ArgumentNullException(nameof(c));
        else throw new GuestException("sc (system call) reached", c);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint LoadReserved(Cpu c, uint ea)
    {
        var v = M.R32(ea);
        c.reserveAddress = ea;
        c.reserveValue = v;
        c.reserved = true;
        return v;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void StoreConditional(Cpu c, uint ea, uint value)
    {
        var ok = false;
        if (c.reserved && c.reserveAddress == ea)
        {
            var expected = System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(c.reserveValue);
            var desired = System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(value);
            ok = Interlocked.CompareExchange(ref *M.Pointer32(ea), desired, expected) == expected;
        }

        c.reserved = false;
        Ppc.SetCrField(c, CONDITION_REGISTER, Combine(ok ? EQUAL : CLEAR, c.so ? OVERFLOW : CLEAR));
    }

    public const long TIMER_HZ = 62_156_250;
    private static readonly long START = Stopwatch.GetTimestamp();

    public static ulong TimeBase(Cpu? c)
    {
        MenuStartup.WaitIfParked();
        return (ulong)((Stopwatch.GetTimestamp() - START - MenuStartup.PausedTicks) * (Int128)TIMER_HZ / Stopwatch.Frequency);
    }
}
