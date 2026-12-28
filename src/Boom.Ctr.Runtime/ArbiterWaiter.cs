namespace Boom.Ctr;

internal sealed class ArbiterWaiter(uint address, KThread thread, long order)
{
    private readonly uint _address = address;
    private readonly KThread _thread = thread;
    private readonly long _order = order;
    internal bool Woken { get; private set; }

    internal static bool Signal(List<ArbiterWaiter> waiters, uint target, int count)
    {
        var selected = waiters.Where(w => w._address == target && !w.Woken)
            .OrderBy(w => w._thread.Priority).ThenBy(w => w._order)
            .Take(count < 0 ? int.MaxValue : count).ToList();
        selected.ForEach(w =>
        {
            w.Woken = true;
            AppCore.Enqueue(w._thread);
        });
        return selected.Count > 0;
    }
}
