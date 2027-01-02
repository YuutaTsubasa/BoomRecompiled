using Boom.Formats.Wiiu;
using Boom.Wiiu;
using Boom.Wiiu.Audio;
using Boom.Titles;

namespace Boom.Launcher;

internal static class LyricEvents
{
    private const int EMPTY = 0, STEP = 1;
    private const long INTERVAL = 200, RETRY = 3000;
    private const string UNLOCK = "[achievement] {0}: {1}", FAILED = "[achievement] Cannot save progress. Will retry.";
    private static readonly string? PATH = LanSession.Requested ? null : Environment.GetEnvironmentVariable(LyricRecord.SETTING);
    private static readonly LyricRoute? ROUTE = Enabled ? new() : null;
    internal static LyricRoute? Route => ROUTE;
    private static readonly TaskCompletionSource<UnlockSound?> SOUND = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static readonly Lock GATE = new();
    private static readonly HashSet<int> PENDING = [];
    private static LyricRecord? _stored;
    private static volatile LyricProgress? _active;
    private static int _bounces, _slot;
    private static bool _changed, _retrying, _paused;
    private static long _next;
    internal static bool Enabled => !string.IsNullOrWhiteSpace(PATH);
    internal static bool ChefComplete => _active?.ChefComplete == true;
    internal static bool TownRepaired => _active?.TownRepaired == true;

    private static NoticeSource _Source()
    {
        var options = Runtime.Options;
        return new(options.WuxPath, options.DiscKeyPath, options.CommonKeyPath);
    }

    internal static void LoadSound(Cpu cpu, IEnumerable<RplSymbol> symbols)
    {
        const string decoder = "HCADecoder_";
        var audio = symbols.Where(symbol => symbol.Name.StartsWith(decoder, StringComparison.Ordinal))
            .DistinctBy(symbol => symbol.Name).ToDictionary(symbol => symbol.Name, symbol => symbol.Value);
        SOUND.TrySetResult(AchievementNotice.LoadSound(() => UnlockSound.Lyric(_Source(), Ax.RATE,
            data => TitleAudio.Decode(cpu, audio, data.Span)), Log.Write));
    }

    internal static AchievementNotice? Notice() =>
        Enabled ? new(LyricAchievement.All, LyricRecord.FONT_ROOT, Poll, Log.Write, AwardTheme.Lyric, _Source(), SOUND.Task) : null;

    internal static void Closed(string path, bool written)
    {
        if (!Enabled) return;

        var slot = LyricProgress.SlotNumber(Path.GetFileName(path));
        if (slot == EMPTY) return;

        lock (GATE)
        {
            _slot = slot;
            _changed = _changed || written;
        }
    }

    internal static void Earn(int id)
    {
        if (!Enabled) return;

        lock (GATE)
        {
            if (_stored?.Has(id) != true) PENDING.Add(id);
        }
    }

    internal static void Bounce()
    {
        if (!Enabled) return;

        lock (GATE)
        {
            if (_stored?.Bounces != LyricAchievement.BOUNCES && _bounces < LyricAchievement.BOUNCES) _bounces++;
        }
    }

    internal static int[] Poll()
    {
        if (!Enabled) return [];

        var now = Environment.TickCount64;
        bool paused = GameOverlay.InSettings;
        if (now < _next && _paused == paused) return [];

        if (_paused && !paused)
        {
            var record = LyricRecord.Read(PATH!);
            bool cleared = _stored != null && (record.Bounces < _stored.Bounces ||
                LyricAchievement.All.Any(item => _stored.Has(item.Id) && !record.Has(item.Id)));
            if (cleared) Runtime.Actions?.ResetAwards();
            lock (GATE) _stored = record;
        }

        _paused = paused;
        var added = Flush();
        _next = now + (_retrying ? RETRY : INTERVAL);
        return added;
    }

    internal static int[] Flush()
    {
        if (!Enabled) return [];

        lock (GATE)
        {
            if (_slot != EMPTY)
            {
                _active = LyricProgress.Read(Fs.SaveRoot, _slot);
                _slot = EMPTY;
            }

            if (_changed)
            {
                PENDING.UnionWith(LyricRecord.FromSlots(LyricProgress.Slots(Fs.SaveRoot)));
                _changed = false;
            }

            if (PENDING.Count == EMPTY && _bounces == EMPTY) return [];

            if (!LyricRecord.Update(PATH!, PENDING.ToArray(), _bounces, false, out var stored, out var added))
            {
                if (!_retrying) Log.Write(FAILED);
                _retrying = true;
                return [];
            }

            _retrying = false;
            _stored = stored;
            _bounces = EMPTY;
            PENDING.Clear();
            Array.ForEach(added, id => Log.Write(string.Format(UNLOCK, id, LyricAchievement.All[id - STEP].Title)));
            return added;
        }
    }
}
