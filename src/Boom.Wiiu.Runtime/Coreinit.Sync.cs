using static BitHelper;
using System.Collections.Concurrent;
using System.Text;

namespace Boom.Wiiu;

internal static partial class Coreinit
{
    private static readonly ConcurrentDictionary<uint, object> LOCKS = new();
    private static object _LockOf(uint address) => LOCKS.GetOrAdd(address, _ => new object());

    private const uint MUTEX_TAG = 0x6D557458;

    [Export("coreinit", "OSInitMutex")]
    [Export("coreinit", "OSInitMutexEx")]
    public static void OsInitMutex(Cpu c)
    {
        _LockOf(c.r3);
        M.W32(c.r3, MUTEX_TAG);
        M.W32(c.r3 + NAME, c.r4);
        M.W32(c.r3 + MUTEX_OWNER, NO_OWNER);
        M.W32(c.r3 + MUTEX_DEPTH, UNLOCKED);
    }

    [Export("coreinit", "OSFastMutex_Init")]
    public static void OsFastMutexInit(Cpu c) => _LockOf(c.r3);

    [Export("coreinit", "OSLockMutex")]
    public static void OsLockMutex(Cpu c)
    {
        Monitor.Enter(_LockOf(c.r3));
        _MutexAcquired(c.r3);
    }

    private static void _MutexAcquired(uint mutex)
    {
        M.W32(mutex + MUTEX_OWNER, Threads.TryCurrent?.Address ?? NO_OWNER);
        M.W32(mutex + MUTEX_DEPTH, M.R32(mutex + MUTEX_DEPTH) + 1);
    }

    [Export("coreinit", "OSUnlockMutex")]
    public static void OsUnlockMutex(Cpu c)
    {
        var l = _LockOf(c.r3);
        if (!Monitor.IsEntered(l)) return;

        var count = M.R32(c.r3 + MUTEX_DEPTH);
        if (count > 0) M.W32(c.r3 + MUTEX_DEPTH, --count);
        if (count == 0) M.W32(c.r3 + MUTEX_OWNER, NO_OWNER);
        Monitor.Exit(l);
    }

    [Export("coreinit", "OSTryLockMutex")]
    public static void OsTryLockMutex(Cpu c)
    {
        var ok = Monitor.TryEnter(_LockOf(c.r3));
        if (ok) _MutexAcquired(c.r3);
        c.r3 = ok ? TRUE : FALSE;
    }

    [Export("coreinit", "OSFastMutex_Lock")]
    public static void OsFastMutexLock(Cpu c) => Monitor.Enter(_LockOf(c.r3));

    [Export("coreinit", "OSFastMutex_Unlock")]
    public static void OsFastMutexUnlock(Cpu c)
    {
        var l = _LockOf(c.r3);
        if (!Monitor.IsEntered(l)) return;

        Monitor.Exit(l);
    }

    [Export("coreinit", "__ghs_mtx_init")]
    public static void GhsMtxInit(Cpu c) => M.W32(c.r3, SystemHeap.Alloc(WORD_BYTES));

    [Export("coreinit", "__ghs_mtx_dst")]
    [Export("coreinit", "__ghs_flock_destroy")]
    public static void GhsMtxDestroy(Cpu c) { }

    [Export("coreinit", "__ghs_mtx_lock")]
    public static void GhsMtxLock(Cpu c) => Monitor.Enter(_LockOf(M.R32(c.r3)));

    [Export("coreinit", "__ghs_mtx_unlock")]
    public static void GhsMtxUnlock(Cpu c)
    {
        var l = _LockOf(M.R32(c.r3));
        if (!Monitor.IsEntered(l)) return;

        Monitor.Exit(l);
    }

    private static readonly object GHS_GLOBAL = new();

    [Export("coreinit", "__ghsLock")]
    public static void GhsLock(Cpu c) => Monitor.Enter(GHS_GLOBAL);

    [Export("coreinit", "__ghsUnlock")]
    public static void GhsUnlock(Cpu c)
    {
        if (!Monitor.IsEntered(GHS_GLOBAL)) return;

        Monitor.Exit(GHS_GLOBAL);
    }

    [Export("coreinit", "__ghs_flock_ptr")]
    public static void GhsFlockPtr(Cpu c) => c.r3 = SystemHeap.Alloc(WORD_BYTES);

    [Export("coreinit", "__ghs_flock_create")]
    public static void GhsFlockCreate(Cpu c) => M.W32(c.r3, SystemHeap.Alloc(WORD_BYTES));

    [Export("coreinit", "__ghs_flock_file")]
    public static void GhsFlockFile(Cpu c) => Monitor.Enter(_LockOf(Combine(c.r3, FILE_LOCK)));

    [Export("coreinit", "__ghs_funlock_file")]
    public static void GhsFunlockFile(Cpu c)
    {
        var l = _LockOf(Combine(c.r3, FILE_LOCK));
        if (!Monitor.IsEntered(l)) return;

        Monitor.Exit(l);
    }

    [Export("coreinit", "__ghs_ftrylock_file")]
    public static void GhsFtrylockFile(Cpu c) => c.r3 = Monitor.TryEnter(_LockOf(Combine(c.r3, FILE_LOCK))) ? FALSE : TRUE;

    private static readonly ConcurrentDictionary<uint, GuestEvent> EVENTS = new();

    private static GuestEvent _EventOf(uint a) => EVENTS.GetOrAdd(a, x => new GuestEvent(x, M.R32(x + EVENT_MODE) == AUTO_RESET, M.R32(x + EVENT_VALUE) != 0));

    [Export("coreinit", "OSInitEvent")]
    public static void OsInitEvent(Cpu c)
    {
        M.W32(c.r3, EVENT_TAG);
        M.W32(c.r3 + NAME, NO_NAME);
        M.W32(c.r3 + EVENT_MODE, c.r5);
        EVENTS[c.r3] = new GuestEvent(c.r3, c.r5 == AUTO_RESET, c.r4 != 0) { Signaled = c.r4 != 0 };
    }

    [Export("coreinit", "OSSignalEvent")]
    [Export("coreinit", "OSSignalEventAll")]
    public static void OsSignalEvent(Cpu c)
    {
        var e = _EventOf(c.r3);
        var physics = c.lr == LanPhysics.SIGNAL ? LanProbe.Pickups?.Physics : null;
        lock (e)
        {
            physics?.Signal(c.r3);
            e.Signaled = true;
            Monitor.PulseAll(e);
        }

        physics?.Finish();
    }

    [Export("coreinit", "OSResetEvent")]
    public static void OsResetEvent(Cpu c)
    {
        var e = _EventOf(c.r3);
        lock (e) e.Signaled = false;
    }

    private static bool _WaitEvent(GuestEvent e, TimeSpan timeout, LanPhysics? physics = null)
    {
        lock (e)
        {
            if (!e.Signaled) physics?.Idle(e.Address);
            if (!e.Signaled && !_WaitSignal(e, timeout)) return false;

            if (e.AutoReset) e.Signaled = false;
            return true;
        }
    }

    private static bool _Wait(object gate, TimeSpan? remaining = null)
    {
        const int pollMs = 250;
        var timeout = remaining ?? Timeout.InfiniteTimeSpan;
        if (!OperatingSystem.IsIOS()) return Monitor.Wait(gate, timeout);

        Threads.CheckExit();
        var poll = TimeSpan.FromMilliseconds(pollMs);
        return Monitor.Wait(gate, timeout == Timeout.InfiniteTimeSpan || timeout > poll ? poll : timeout);
    }

    private static bool _WaitSignal(GuestEvent e, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        EventPump.RunUntil(() =>
        {
            var left = deadline - DateTime.UtcNow;
            if (timeout != Timeout.InfiniteTimeSpan && left <= TimeSpan.Zero) return true;

            _Wait(e, timeout == Timeout.InfiniteTimeSpan ? Timeout.InfiniteTimeSpan : left);
            return e.Signaled;
        });
        return e.Signaled;
    }

    [Export("coreinit", "OSWaitEvent")]
    public static void OsWaitEvent(Cpu c) => _WaitEvent(_EventOf(c.r3), Timeout.InfiniteTimeSpan,
        c.lr == LanPhysics.WAIT ? LanProbe.Pickups?.Physics : null);

    [Export("coreinit", "OSWaitEventWithTimeout")]
    public static void OsWaitEventWithTimeout(Cpu c)
    {
        var ns = Combine(ShiftLeft((ulong)c.r5, WORD_BITS), c.r6);
        c.r3 = _WaitEvent(_EventOf(c.r3), TimeSpan.FromTicks((long)(ns / NS_PER_TICK))) ? TRUE : FALSE;
    }

    private static readonly ConcurrentDictionary<uint, GuestSemaphore> SEMAPHORES = new();

    [Export("coreinit", "OSInitSemaphore")]
    public static void OsInitSemaphore(Cpu c)
    {
        SEMAPHORES[c.r3] = new GuestSemaphore((int)c.r4);
        M.W32(c.r3, SEMAPHORE_TAG);
        M.W32(c.r3 + SEMAPHORE_COUNT, c.r4);
    }

    [Export("coreinit", "OSWaitSemaphore")]
    public static void OsWaitSemaphore(Cpu c)
    {
        var s = SEMAPHORES.GetOrAdd(c.r3, _ => new GuestSemaphore(EMPTY));
        lock (s)
        {
            if (s.Count <= 0) EventPump.RunUntil(() => _Wait(s) && s.Count > 0);
            var at = c.r3;
            c.r3 = (uint)s.Count--;
            M.W32(at + SEMAPHORE_COUNT, (uint)s.Count);
        }

        c.WorkerPoll = BlockingWorkerPoll.AfterWait(c.lr, Runtime.WorkerWaitReturn);
    }

    [Export("coreinit", "OSTryWaitSemaphore")]
    public static void OsTryWaitSemaphore(Cpu c)
    {
        var s = SEMAPHORES.GetOrAdd(c.r3, _ => new GuestSemaphore(EMPTY));
        lock (s)
        {
            var previous = s.Count;
            if (SemaphorePoll.ENABLED) c.SemaphorePoll.Observe(s, previous);
            if (s.Count > 0) s.Count--;
            M.W32(c.r3 + SEMAPHORE_COUNT, (uint)s.Count);
            c.r3 = (uint)previous;
        }
    }

    [Export("coreinit", "OSSignalSemaphore")]
    public static void OsSignalSemaphore(Cpu c)
    {
        var s = SEMAPHORES.GetOrAdd(c.r3, _ => new GuestSemaphore(EMPTY));
        lock (s)
        {
            var at = c.r3;
            c.r3 = (uint)s.Count++;
            M.W32(at + SEMAPHORE_COUNT, (uint)s.Count);
            Monitor.PulseAll(s);
        }
    }

    private static readonly ConcurrentDictionary<uint, MessageQueue> QUEUES = new();

    [Export("coreinit", "OSInitMessageQueue")]
    public static void OsInitMessageQueue(Cpu c) => QUEUES[c.r3] = new MessageQueue(c.r5);

    [Export("coreinit", "OSSendMessage")]
    public static void OsSendMessage(Cpu c)
    {
        var q = QUEUES.GetOrAdd(c.r3, _ => new MessageQueue(DEFAULT_CAPACITY));
        var blocking = HasAny(c.r5, BLOCKING);
        lock (q)
        {
            if (q.Messages.Count >= q.Capacity)
            {
                if (!blocking) { c.r3 = FAILED; return; }

                EventPump.RunUntil(() => _Wait(q) && !(q.Messages.Count >= q.Capacity));
            }

            q.Messages.Enqueue(M.Span(c.r4, MESSAGE_BYTES).ToArray());
            Monitor.PulseAll(q);
        }

        c.r3 = SUCCESS;
    }

    [Export("coreinit", "OSReceiveMessage")]
    public static void OsReceiveMessage(Cpu c)
    {
        var q = QUEUES.GetOrAdd(c.r3, _ => new MessageQueue(DEFAULT_CAPACITY));
        var blocking = HasAny(c.r5, BLOCKING);
        lock (q)
        {
            if (q.Messages.Count == 0)
            {
                if (!blocking) { c.r3 = FAILED; return; }

                EventPump.RunUntil(() => _Wait(q) && !(q.Messages.Count == 0));
            }

            q.Messages.Dequeue().CopyTo(M.Span(c.r4, MESSAGE_BYTES));
            Monitor.PulseAll(q);
        }

        c.r3 = SUCCESS;
    }
}
