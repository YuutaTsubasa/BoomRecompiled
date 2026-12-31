namespace Boom.Wiiu.Gpu;

internal sealed class StageWrites
{
    private const int MAX_PENDING = 16, EMPTY = 0;
    private Task _last = Task.CompletedTask;
    private int _pending;

    internal void Enqueue(ProgramCache cache, string path, uint stage, ReadOnlySpan<byte> binary)
    {
        if (_last.IsCompleted || _pending == MAX_PENDING) Flush();

        var snapshot = binary.ToArray();
        _last = _last.ContinueWith(previous =>
        {
            previous.GetAwaiter().GetResult();
            cache.Write(path, stage, snapshot);
        }, TaskScheduler.Default);
        ++_pending;
    }

    internal void Flush()
    {
        _last.GetAwaiter().GetResult();
        _last = Task.CompletedTask;
        _pending = EMPTY;
    }
}
