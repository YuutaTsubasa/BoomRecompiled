using static BitHelper;
using System.Diagnostics;

namespace Boom.Ctr;

public static partial class Kernel
{
    private static void _CreateThread(Cpu c)
    {
        var t = _NewThread(c.R1, c.R2, Without(c.R3, FULL_ACCESS), (int)c.R0);
        t.Core = (int)c.R4;
        AppCore.Enqueue(t);
        Runtime.Log(string.Format(CREATE_TRACE, t.Id, c.R1, c.R0, (int)c.R4));
        c.R1 = Add(t);
        t.Host!.Start();
        c.R0 = OK;

        if (!AppCore.Outranked(Current)) return;

        AppCore.Release(Current);
    }

    private static void _SleepThread(Cpu c)
    {
        var ns = _Timeout64(c.R0, c.R1);
        AppCore.Release(Current);
        if (ns <= 0) Thread.Yield();
        else Thread.Sleep((int)Math.Max(INITIAL_COUNT, (ns + ROUND_NANOS) / NANOS_PER_MS));
        c.R0 = OK;
    }

    private static void _ReleaseMutex(Cpu c)
    {
        var m = Get<KMutex>(c.R0);
        if (m is null) { c.R0 = INVALID_HANDLE; return; }

        lock (SCHED)
        {
            if (m.Owner == Current && --m.Count <= 0) { m.Owner = null; m.Count = EMPTY; }

            Monitor.PulseAll(SCHED);
        }

        c.R0 = OK;
    }

    private static void _ReleaseSemaphore(Cpu c)
    {
        var s = Get<KSemaphore>(c.R1);
        if (s is null) { c.R0 = INVALID_HANDLE; return; }

        lock (SCHED)
        {
            c.R1 = (uint)s.Count;
            s.Count = Math.Min(s.Max, s.Count + (int)c.R2);
            Monitor.PulseAll(SCHED);
        }

        c.R0 = OK;
    }

    private static void _SetTimer(Cpu c)
    {
        var t = Get<KTimer>(c.R0);
        if (t is null) { c.R0 = INVALID_HANDLE; return; }

        var initial = _Timeout64(c.R2, c.R3);
        var interval = _Timeout64(c.R1, c.R4);
        t.Host?.Dispose();
        t.Host = new Timer(_ =>
        {
            if (Runtime.Exiting) { t.Host?.Dispose(); return; }

            lock (SCHED) { t.Signaled = true; Monitor.PulseAll(SCHED); }
        }, null, TimeSpan.FromTicks(Math.Max(EMPTY, initial / MAX_WAIT_MS)), interval > 0 ? TimeSpan.FromTicks(Math.Max(INITIAL_COUNT, interval / MAX_WAIT_MS)) : System.Threading.Timeout.InfiniteTimeSpan);
        c.R0 = OK;
    }

    private static void _WaitSynchronizationN(Cpu c)
    {
        var handles = new uint[c.R2];
        var bytes = System.Runtime.InteropServices.MemoryMarshal.AsBytes(handles.AsSpan());
        if (!bytes.IsEmpty) M.Span(c.R1, bytes.Length).CopyTo(bytes);
        WaitSynchronization(c, handles, c.R3 != 0, _Timeout64(c.R0, c.R4), out var index);
        c.R1 = (uint)index;
    }

    public static void WaitSynchronization(Cpu c, uint[] handles, bool all, long timeoutNs, out int index)
    {
        var t = Current;
        var objects = handles.Select(h => h == CURRENT_THREAD ? t : Get<KObject>(h)).ToArray();
        index = NO_INDEX;
        if (objects.Any(o => o is null)) { c.R0 = INVALID_HANDLE; return; }

        var deadline = timeoutNs < 0 ? long.MaxValue : Environment.TickCount64 + Math.Max(EMPTY, timeoutNs / NANOS_PER_MS);
        int ready = NO_INDEX;
        bool TryAcquire()
        {
            ready = all ? _AcquireAll(objects, t) : _AcquireFirst(objects, t);
            if (ready >= 0) return true;

            var left = deadline - Environment.TickCount64;
            if (timeoutNs == 0 || left <= 0 || Runtime.Exiting) return true;

            WAITS[t.Id] = string.Format(WAIT_DESCRIPTION, all ? WAIT_ALL : string.Empty,
                string.Join(SEPARATOR, objects.Select(o => string.Format(OBJECT_NAME, o!.GetType().Name, o.Name))), c.R14);
            AppCore.Release(t);
            Monitor.Wait(SCHED, (int)Math.Min(left, WAKE_INTERVAL_MS));
            return false;
        }

        lock (SCHED)
        {
            if (!TryAcquire()) EventPump.RunUntil(TryAcquire);
            WAITS.TryRemove(t.Id, out _);
            index = ready;
            c.R0 = ready < 0 ? TIMEOUT : OK;
        }
    }

    private static int _AcquireAll(KObject?[] objects, KThread thread)
    {
        if (!objects.All(obj => obj!.Ready(thread))) return NO_INDEX;

        Array.ForEach(objects, obj => obj!.Acquire(thread));
        return EMPTY;
    }

    private static int _AcquireFirst(KObject?[] objects, KThread thread)
    {
        var index = Array.FindIndex(objects, obj => obj!.Ready(thread));
        if (index >= 0) objects[index]!.Acquire(thread);
        return index;
    }

    public static readonly System.Collections.Concurrent.ConcurrentDictionary<uint, string> WAITS = new();
    private static readonly List<ArbiterWaiter> ARBITER_WAITERS = new();
    private static long _arbiterOrder;

    private static void _ArbitrateAddress(Cpu c)
    {
        var address = c.R1;
        var type = c.R2;
        var value = (int)c.R3;
        lock (SCHED)
        {
            c.R0 = type switch
            {
                0 => _Signal(address, value),
                WAIT_LESS or WAIT_TIMED or DECREMENT or DECREMENT_TIMED =>
                    _WaitForSignal(address, type, value, _Timeout64(c.R4, c.R5), c.R14),
                _ => throw new GuestException($"ArbitrateAddress type {type}", c)
            };
        }
    }

    private static uint _Signal(uint address, int count)
    {
        var selected = ARBITER_WAITERS.Where(w => w.Address == address && !w.Woken)
            .OrderBy(w => w.Thread.Priority).ThenBy(w => w.Order)
            .Take(count < 0 ? int.MaxValue : count).ToList();
        selected.ForEach(w => w.Woken = true);
        if (selected.Count > 0) Monitor.PulseAll(SCHED);
        return OK;
    }

    private static uint _WaitForSignal(uint address, uint type, int value, long timeout, uint lr)
    {
        var current = (int)M.R32(address);
        if (current >= value) return OK;

        if (type is DECREMENT or DECREMENT_TIMED) M.W32(address, (uint)(current - 1));
        var waiter = new ArbiterWaiter { Address = address, Thread = Current, Order = _arbiterOrder++ };
        ARBITER_WAITERS.Add(waiter);
        var timed = type is WAIT_TIMED or DECREMENT_TIMED && timeout >= 0;
        var deadline = Environment.TickCount64 + (timed ? timeout / NANOS_PER_MS : EMPTY);
        WAITS[Current.Id] = string.Format(ARBITRATION_TRACE, address, M.R32(address), value, lr);
        AppCore.Release(Current);
        EventPump.RunUntil(() =>
        {
            var left = timed ? deadline - Environment.TickCount64 : SNAPSHOT_DELAY;
            if (left <= 0) return true;

            Monitor.Wait(SCHED, (int)Math.Min(left, SNAPSHOT_DELAY));
            return waiter.Woken || Runtime.Exiting;
        });
        ARBITER_WAITERS.Remove(waiter);
        WAITS.TryRemove(Current.Id, out _);
        return waiter.Woken ? OK : TIMEOUT;
    }

    private static void _ConnectToPort(Cpu c)
    {
        var name = M.ReadCString(c.R1, PORT_NAME_BYTES);
        Runtime.Log(string.Format(PORT_TRACE, name));
        if (name == ERROR_PORT) { c.R1 = Add(new KSession(new ErrF())); c.R0 = OK; return; }

        if (name != SERVICE_PORT) { c.R0 = NOT_FOUND; return; }

        c.R1 = Add(new KSession(Services.SRV));
        c.R0 = OK;
    }

    private static void _SendSyncRequest(Cpu c)
    {
        var session = Get<KSession>(c.R0);
        if (session is null) { c.R0 = INVALID_HANDLE; return; }

        session.Service.Handle(new IpcRequest(c.Tls + COMMAND_OFFSET));
        c.R0 = OK;
    }
}
