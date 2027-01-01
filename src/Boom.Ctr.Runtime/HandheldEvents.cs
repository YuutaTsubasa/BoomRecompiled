using Boom.Ctr;
using Boom.Titles;

namespace Boom.Launcher;

internal static class HandheldEvents
{
    private const int FIRST = 0, STEP = 1;
    private const long INTERVAL = 200, RETRY = 3000;
    private const string UNLOCK = "[achievement] {0}: {1}", FAILED = "[achievement] Cannot save progress. Will retry.";
    private static readonly Lock GATE = new();
    private static readonly HashSet<int> PENDING = [];
    private static HandheldSet _set = HandheldSet.CRYSTAL;
    private static string? _path;
    private static bool _fire => _set == HandheldSet.FIRE;
    private static volatile CrystalAwards? _active;
    private static HandheldRecord? _stored;
    private static bool _changed, _retrying, _paused;
    private static long _next;
    internal static bool Enabled { get; private set; }

    internal static void Start(ulong id)
    {
        _set = id is Guest.FIRE_ID or Guest.FIRE_EU_ID ? HandheldSet.FIRE : HandheldSet.CRYSTAL;
        _path = Environment.GetEnvironmentVariable(_set.Setting);
        Enabled = (_fire || id is Guest.CRYSTAL_ID or Guest.CRYSTAL_EU_ID) && !string.IsNullOrWhiteSpace(_path);
        if (!Enabled) return;

        _active = _fire ? null : CrystalProgress.Awards(Hle.SaveDir);
        int[] ids = _active?.Earned ?? FireProgress.Awards(Hle.SaveDir).Earned;
        HandheldRecord.Update(_set, _path!, ids, false, out _stored, out _);
    }

    internal static AchievementNotice? Notice(bool headless)
    {
        if (!Enabled) return null;

        var source = new NoticeSource(Hle.CciPath);
        bool fire = _fire;
        var sound = headless ? Task.FromResult<UnlockSound?>(null) :
            Task.Run(() => AchievementNotice.LoadSound(() => UnlockSound.Handheld(source, DspMixer.RATE, fire), Runtime.Log));
        var theme = fire ? AwardTheme.Fire : AwardTheme.Crystal;
        return new(_set.Items, _set.FontRoot, Poll, Runtime.Log, theme, source, sound);
    }

    internal static bool ClearedBeach(int slot) =>
        _active is { } data && slot >= FIRST && slot < data.BeachCleared.Length && data.BeachCleared[slot];

    internal static void Closed(string path)
    {
        if (!Enabled || !Path.GetFileName(path).Equals(_fire ? FireProgress.FILE_NAME : CrystalProgress.FILE_NAME,
            StringComparison.OrdinalIgnoreCase)) return;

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
            lock (GATE) HandheldRecord.Update(_set, _path!, [], false, out _stored, out _);
        }

        _paused = paused;
        var added = Flush();
        _next = now + (_retrying ? RETRY : INTERVAL);
        return added;
    }

    private static void _Refresh()
    {
        _changed = false;
        if (_fire)
        {
            PENDING.UnionWith(FireProgress.Awards(Hle.SaveDir).Earned);
            return;
        }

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

            if (!HandheldRecord.Update(_set, _path!, PENDING.ToArray(), false, out var current, out var added))
            {
                if (!_retrying) Runtime.Log(FAILED);
                _retrying = true;
                return [];
            }

            _retrying = false;
            _stored = current;
            PENDING.Clear();
            Array.ForEach(added, id => Runtime.Log(string.Format(UNLOCK, id, _set.Items[id - STEP].Title)));
            return added;
        }
    }
}
