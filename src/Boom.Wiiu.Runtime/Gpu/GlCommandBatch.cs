namespace Boom.Wiiu.Gpu;

internal sealed class GlCommandBatch<T>(Action<T, List<Action>?> enqueue)
{
    internal const int CAPACITY = 32, MAX_DRAWS = 16;
    private const int IDLE = 0;
    private readonly Lock _gate = new();
    private List<Action>? _pending;
    private int _submitted;
    private bool _draining;
    private int _drawCount;

    private bool HasPendingInvalidation => _drawCount != (_pending?.Count ?? IDLE);

    public bool TryRecord(Func<int, Action?> capture)
    {
        lock (_gate)
        {
            if (_submitted != IDLE || _drawCount >= MAX_DRAWS || HasPendingInvalidation) return false;

            if (capture(_drawCount) is not { } draw) return false;

            (_pending ??= []).Add(draw);
            _drawCount++;
            return true;
        }
    }

    public bool NeedsFlush
    {
        get { lock (_gate) return _pending != null || _draining; }
    }

    public bool TryAppend(Action invalidate)
    {
        lock (_gate)
        {
            if (_submitted != IDLE || _pending?.Count >= CAPACITY) return false;

            (_pending ??= []).Add(invalidate);
            return true;
        }
    }

    public void Submit(T work)
    {
        lock (_gate)
        {
            enqueue(work, _pending);
            _submitted++;
            _draining = _draining || _pending != null;
            _pending = null;
            _drawCount = IDLE;
        }
    }

    public void Complete()
    {
        lock (_gate)
        {
            _submitted--;
            _draining = false;
        }
    }
}
