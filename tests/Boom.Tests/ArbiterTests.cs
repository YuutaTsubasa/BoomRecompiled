using Boom.Ctr;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class ArbiterTests
{
    internal static void WakeOrder()
    {
        const uint address = 32, unrelated = 64;
        const int low = 48, high = 26, first = 0, second = 1, third = 2;
        const int wakeNone = 0, wakeSingle = 1, wakeAll = -1, systemCore = 1;
        var owner = new KThread { Priority = low };
        var worker = new KThread { Priority = high };
        var peer = new KThread { Priority = high };
        var background = new KThread { Priority = low };
        var next = new ArbiterWaiter(address, worker, second);
        var later = new ArbiterWaiter(address, peer, third);
        var last = new ArbiterWaiter(address, background, first);
        var system = new ArbiterWaiter(unrelated, new KThread { Core = systemCore, Priority = high }, first);
        List<ArbiterWaiter> waiting = [last, later, next, system];
        AppCore.Acquire(owner);
        try
        {
            Equal(true, ArbiterWaiter.Signal(waiting, unrelated, wakeAll));
            Equal(false, AppCore.PreemptPending);
            Equal(false, ArbiterWaiter.Signal(waiting, address, wakeNone));
            Equal(true, ArbiterWaiter.Signal(waiting, address, wakeSingle));
            Equal(true, next.Woken);
            Equal(false, later.Woken);
            Equal(false, last.Woken);
            Equal(true, AppCore.PreemptPending);
            Equal(true, AppCore.Outranked(owner));
            Equal(owner, AppCore.Owner);
            AppCore.Release(worker);
            Equal(false, AppCore.PreemptPending);
            Equal(true, ArbiterWaiter.Signal(waiting, address, wakeAll));
            Equal(true, later.Woken);
            Equal(true, last.Woken);
            Equal(true, AppCore.PreemptPending);
            Equal(false, ArbiterWaiter.Signal(waiting, address, wakeAll));
            AppCore.Release(peer);
            Equal(false, AppCore.PreemptPending);
        }
        finally
        {
            AppCore.Release(worker);
            AppCore.Release(peer);
            AppCore.Release(background);
            AppCore.Release(owner);
        }
    }
}
