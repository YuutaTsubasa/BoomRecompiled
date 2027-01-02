namespace Boom.Wiiu.Gpu;

internal sealed class StageWorker
{
    internal readonly record struct Result(string Key, byte[] Data);

    private const int MIN_PROCESSORS = 4;
    private readonly Dictionary<string, byte[]> _ready = [];
    private Task<Result?[]>? _job;

    internal bool Busy => _job is { IsCompleted: false };

    internal bool StartPixel(int processors, string path, IReadOnlySet<string> seen, Func<Result?> compile)
    {
        if (processors < MIN_PROCESSORS || seen.Contains(path) || _ready.ContainsKey(path) || File.Exists(path)) return false;

        return TryStart(compile);
    }

    internal bool TryStart(params Func<Result?>[] work)
    {
        if (_job != null || work.Length == 0) return false;

        _job = Task.Run(() => Array.ConvertAll(work, compile => compile()));
        return true;
    }

    internal void Finish()
    {
        if (_job == null) return;

        Array.ForEach(_job.GetAwaiter().GetResult(), value =>
        {
            if (value is { } result) _ready.TryAdd(result.Key, result.Data);
        });
        _job = null;
    }

    internal byte[]? Take(string path)
    {
        if (_job is { IsCompleted: true }) Finish();
        return _ready.Remove(path, out var bytes) ? bytes : null;
    }

    internal void Clear()
    {
        Finish();
        _ready.Clear();
    }
}
