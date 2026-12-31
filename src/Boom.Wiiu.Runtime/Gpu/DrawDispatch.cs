namespace Boom.Wiiu.Gpu;

internal sealed class DrawDispatch(Action<Action> execute)
{
    private readonly Lock _gate = new();
    private int _reservedWork;
    private bool _stopped;

    public void Queued() => Interlocked.Increment(ref _reservedWork);

    public void Dispatch(Action action)
    {
        lock (_gate)
        {
            try { execute(action); }
            finally { Interlocked.Decrement(ref _reservedWork); }
        }
    }

    public bool TryExecute(Action action)
    {
        lock (_gate)
        {
            if (_stopped || Volatile.Read(ref _reservedWork) != 0) return false;

            execute(action);
            return true;
        }
    }

    public void Tick(Action tick)
    {
        lock (_gate) tick();
    }

    public void Stop()
    {
        lock (_gate) _stopped = true;
    }
}
