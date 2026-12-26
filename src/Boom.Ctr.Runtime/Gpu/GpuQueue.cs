using System.Collections.Concurrent;

namespace Boom.Ctr.Gpu;

internal sealed class GpuQueue(Action present, Action<Exception> report)
{
    private sealed class Work
    {
        public Action? Action;
        public readonly ManualResetEventSlim Done = new(false);
    }

    private readonly BlockingCollection<Work?> _pending = new();
    [ThreadStatic] private static Work? _work;
    private Thread? _worker;
    private bool _presentQueued;

    public void Run() => Run(null);

    public void Run(Action? tick)
    {
        _worker = Thread.CurrentThread;
        try { FramePacer.Consume(_pending, _Dispatch, tick); }
        finally { _worker = null; }
    }

    public void Complete()
    {
        lock (_pending) _pending.CompleteAdding();
    }

    public void PostPresent()
    {
        lock (_pending)
        {
            if (_pending.IsAddingCompleted || _presentQueued) return;

            _presentQueued = true;
            _pending.Add(null);
        }
    }

    public void Invoke(Action action)
    {
        if (Thread.CurrentThread == _worker) { action(); return; }

        var work = _work ??= new Work();
        lock (_pending)
        {
            if (_pending.IsAddingCompleted) return;

            work.Action = action;
            work.Done.Reset();
            _pending.Add(work);
        }

        work.Done.Wait();
        work.Action = null;
    }

    private bool _Dispatch(Work? work)
    {
        try
        {
            if (work == null) present();
            else work.Action!();
        }
        catch (Exception error) { report(error); }
        finally
        {
            if (work == null) { lock (_pending) _presentQueued = false; }
            else work.Done.Set();
        }

        return true;
    }
}
