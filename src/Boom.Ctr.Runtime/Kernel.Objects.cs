using static BitHelper;
using System.Diagnostics;

namespace Boom.Ctr;

public abstract class KObject
{
    public string Name = string.Empty;
    public virtual bool Ready(KThread t) => false;
    public virtual void Acquire(KThread t) { }
}

public sealed class KEvent(int resetType) : KObject
{
    private const int STICKY = 1;
    public int ResetType = resetType;
    public bool Signaled;
    public override bool Ready(KThread t) => Signaled;
    public override void Acquire(KThread t)
    {
        if (ResetType == STICKY) return;

        Signaled = false;
    }
    public void Signal() { lock (Kernel.SCHED) { Signaled = true; Monitor.PulseAll(Kernel.SCHED); } }
}

public sealed class KMutex : KObject
{
    public KThread? Owner;
    public int Count;
    public override bool Ready(KThread t) => Owner is null || Owner == t;
    public override void Acquire(KThread t) { Owner = t; Count++; }
}

public sealed class KSemaphore(int count, int max) : KObject
{
    public int Count = count, Max = max;
    public override bool Ready(KThread t) => Count > 0;
    public override void Acquire(KThread t) => Count--;
}

public sealed class KTimer(int resetType) : KObject
{
    private const int STICKY = 1;
    public int ResetType = resetType;
    public bool Signaled;
    public Timer? Host;
    public override bool Ready(KThread t) => Signaled;
    public override void Acquire(KThread t)
    {
        if (ResetType == STICKY) return;

        Signaled = false;
    }
}

public sealed class KThread : KObject
{
    private const int INITIAL_ID = 1;
    public uint Id;
    public Cpu Cpu = new();
    public Thread? Host;
    public bool Done;
    public int Priority;
    public int Core;
    public bool AppCore => Core != INITIAL_ID;
    public bool Reacquire;
    public override bool Ready(KThread t) => Done;
}

public static class AppCore
{
    private const int WAIT_INTERVAL = 2;
    private const string UNOWNED = "none";
    private const string PRIORITY_TEXT = "{0} (prio 0x{1:X})";
    private const string LIST_SEPARATOR = ", ";
    private const string THREAD_TEXT = "{0} (0x{1:X})";
    private const string QUEUE_TEXT = "owner {0}, queued [{1}]";
    private static readonly object LOCK = new();
    private static readonly List<KThread> QUEUE = new();
    private static KThread? _owner;

    public static void Enqueue(KThread t)
    {
        if (!t.AppCore) return;

        lock (LOCK)
        {
            if (!QUEUE.Contains(t)) QUEUE.Add(t);
            _UpdatePreempt();
        }
    }

    public static void Acquire(KThread t)
    {
        t.Reacquire = false;
        if (!t.AppCore) return;

        lock (LOCK)
        {
            if (!QUEUE.Contains(t)) QUEUE.Add(t);
            _UpdatePreempt();

            if (_owner != null || _Next() != t)
                EventPump.RunUntil(() =>
                {
                    Monitor.Wait(LOCK, WAIT_INTERVAL);
                    return _owner == null && _Next() == t;
                });

            QUEUE.Remove(t);
            _owner = t;
            _UpdatePreempt();
        }
    }

    public static volatile bool PreemptPending;

    private static void _UpdatePreempt() => PreemptPending = _owner is { } o && QUEUE.Any(q => q.Priority < o.Priority);

    public static void Release(KThread t)
    {
        if (!t.AppCore) return;

        lock (LOCK)
        {
            if (_owner == t)
            {
                _owner = null;
                t.Reacquire = true;
            }
            else if (!QUEUE.Remove(t)) return;

            _UpdatePreempt();
            Monitor.PulseAll(LOCK);
        }
    }

    public static KThread? Owner { get { lock (LOCK) return _owner; } }

    public static string Describe()
    {
        lock (LOCK) return string.Format(QUEUE_TEXT, (_owner is null ? UNOWNED : string.Format(PRIORITY_TEXT, _owner.Id, _owner.Priority)), string.Join(LIST_SEPARATOR, QUEUE.Select(q => string.Format(THREAD_TEXT, q.Id, q.Priority))));
    }

    public static bool Outranked(KThread t)
    {
        lock (LOCK) return QUEUE.Any(q => q.Priority < t.Priority);
    }

    private static KThread? _Next()
    {
        return QUEUE.MinBy(thread => thread.Priority);
    }
}

public sealed class KArbiter : KObject;

public sealed class KSharedMemory : KObject
{
    public uint Address, Size;
}

public sealed class KResourceLimit : KObject;

public sealed class KProcess : KObject;

public sealed class KSession(Service service) : KObject
{
    public Service Service = service;
}
