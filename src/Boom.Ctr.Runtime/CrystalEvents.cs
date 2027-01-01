using Boom.Ctr;

namespace Boom.Launcher;

internal static class CrystalEvents
{
    private const int FIRST = 0, STEP = 1;
    private const long INTERVAL = 200, RETRY = 3000;
    private const string UNLOCK = "[achievement] {0}: {1}", FAILED = "[achievement] Cannot save progress. Will retry.";
    private static readonly Lock GATE = new();
    private static readonly HashSet<int> PENDING = [];
    private static readonly string? PATH = Environment.GetEnvironmentVariable(CrystalRecord.SETTING);
    private static volatile CrystalAwards? _active;
    private static CrystalRecord? _stored;
    private static bool _changed, _retrying, _paused;
    private static long _next;
    internal static bool Enabled { get; private set; }

    internal static void Start(ulong id)
    {
        Enabled = id is Guest.CRYSTAL_ID or Guest.CRYSTAL_EU_ID && !string.IsNullOrWhiteSpace(PATH);
        if (!Enabled) return;

        _active = CrystalProgress.Awards(Hle.SaveDir);
        CrystalRecord.Update(PATH!, _active.Earned, false, out _stored, out _);
    }

    internal static bool ClearedBeach(int slot) =>
        _active is { } data && slot >= FIRST && slot < data.BeachCleared.Length && data.BeachCleared[slot];

    internal static void Closed(string path)
    {
        if (!Enabled || !Path.GetFileName(path).Equals(CrystalProgress.FILE_NAME, StringComparison.OrdinalIgnoreCase)) return;

        lock (GATE) _changed = true;
    }

    internal static void Earn(int id)
    {
        if (!Enabled) return;

        lock (GATE)
        {
            if (_stored?.Has(id) != true) PENDING.Add(id);
        }
    }

    internal static int[] Poll()
    {
        var now = Environment.TickCount64;
        var paused = GameOverlay.InSettings;
        if (now < _next && paused == _paused) return [];

        if (_paused && !paused)
        {
            lock (GATE) CrystalRecord.Update(PATH!, [], false, out _stored, out _);
        }

        _paused = paused;
        var added = Flush();
        _next = now + (_retrying ? RETRY : INTERVAL);
        return added;
    }

    private static void _Refresh()
    {
        _changed = false;
        if (CrystalProgress.ReadAwards(Hle.SaveDir) is not { } current) return;

        if (_active != null && current.Improved(_active)) PENDING.Add(CrystalAchievement.BEST_TIME);
        PENDING.UnionWith(current.Earned);
        _active = current;
    }

    internal static int[] Flush()
    {
        if (!Enabled) return [];

        lock (GATE)
        {
            if (_changed) _Refresh();
            if (PENDING.Count == FIRST) return [];

            if (!CrystalRecord.Update(PATH!, PENDING.ToArray(), false, out var current, out var added))
            {
                if (!_retrying) Runtime.Log(FAILED);
                _retrying = true;
                return [];
            }

            _retrying = false;
            _stored = current;
            PENDING.Clear();
            Array.ForEach(added, id => Runtime.Log(string.Format(UNLOCK, id, CrystalAchievement.ALL[id - STEP].Title)));
            return added;
        }
    }
}
