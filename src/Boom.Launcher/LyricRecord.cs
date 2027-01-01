using System.Text.Json;
using static Boom.Launcher.LyricAchievement;

namespace Boom.Launcher;

internal enum LyricAwards { None, Story, Complete }

internal sealed class LyricRecord
{
    private readonly record struct Snapshot(int Version, int Bounces, Dictionary<int, long> Earned);

    internal const string SETTING = "BOOM_LYRIC_ACHIEVEMENTS", FONT_ROOT = "BOOM_LYRIC_FONT_ROOT";
    internal const string FILE_NAME = "rol.achievements";
    private const string TEMP = ".tmp", GATE = ".lock";
    private const int EMPTY = 0, FIRST = 1, VERSION = 1, MAX_SIZE = 16384;
    private const int RINGS = 44, ALL_RINGS = 45, UPGRADES = 50, FIRST_AREA = 32, LAST_AREA = 43;
    private const int RING_THRESHOLD = 1000, FIRST_GOAL = 1;
    private const string AREA = "Crowns {0}/{1}     Shinies {2}/{3}     Chests {4}/{5}";
    private const string PROGRESS = "{0} / {1}", PERCENT = "{0:0.##}%";
    private readonly Dictionary<int, long> _earned;
    internal int Bounces { get; }
    internal int Count => _earned.Count;
    internal bool Has(int id) => _earned.ContainsKey(id);
    internal LyricAwards Reward => Has(COMPLETE)
        ? LyricAwards.Complete
        : Has(STORY)
            ? LyricAwards.Story
            : LyricAwards.None;

    private LyricRecord(int bounces = EMPTY, Dictionary<int, long>? earned = null)
    {
        Bounces = bounces;
        _earned = earned ?? [];
    }

    internal static int[] FromSlots(LyricProgress?[] slots) =>
        slots.OfType<LyricProgress>().SelectMany(slot => slot.Earned).Distinct().ToArray();

    internal static LyricRecord Read(string path)
    {
        try { return _Load(path); }
        catch (Exception error) when (_Recoverable(error)) { return new(); }
    }

    private static bool _Recoverable(Exception error) =>
        error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException;

    private static LyricRecord _Load(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists) return new();

        if (file.Length > MAX_SIZE) throw new InvalidDataException();

        var text = File.ReadAllText(path).Trim();
        if (text == nameof(LyricAwards.None)) return new();

        if (text == nameof(LyricAwards.Story)) return new(EMPTY, new() { [STORY] = EMPTY });

        if (text == nameof(LyricAwards.Complete)) return new(EMPTY, new() { [STORY] = EMPTY, [COMPLETE] = EMPTY });

        var data = JsonSerializer.Deserialize<Snapshot>(text);
        if (data.Version != VERSION || data.Bounces is < EMPTY or > BOUNCES || data.Earned == null ||
            data.Earned.Keys.Any(id => id < FIRST || id > All.Length)) throw new InvalidDataException();

        return new(data.Bounces, data.Earned);
    }

    internal static bool Update(string path, int[] ids, int bounces, bool clear, out LyricRecord record, out int[] added)
    {
        record = new();
        added = [];
        try
        {
            if (!File.Exists(path) && ids.Length == EMPTY && bounces == EMPTY) return true;

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var gate = File.Open(path + GATE, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
            var previous = clear ? new() : _Load(path);
            var current = previous._Merge(ids, bounces);
            if (clear || current.Count != previous.Count || current.Bounces != previous.Bounces)
                current._Save(path);

            record = current;
            added = current._earned.Keys.Except(previous._earned.Keys).ToArray();
            return true;
        }
        catch (Exception error) when (_Recoverable(error)) { return false; }
    }

    private LyricRecord _Merge(int[] ids, int bounces)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var count = Math.Min(BOUNCES, Bounces + Math.Clamp(bounces, EMPTY, BOUNCES));
        var earned = new Dictionary<int, long>(_earned);
        Array.ForEach(ids, id =>
        {
            if (id >= FIRST && id <= All.Length && id != ALL_REGULAR) earned.TryAdd(id, now);
        });
        if (count > EMPTY) earned.TryAdd(FIRST_BOUNCE, now);
        if (count == BOUNCES) earned.TryAdd(BOUNCE_GOAL, now);
        if (Enumerable.Range(FIRST, COMPLETE).All(earned.ContainsKey)) earned.TryAdd(ALL_REGULAR, now);

        return new(count, earned);
    }

    private void _Save(string path)
    {
        File.WriteAllText(path + TEMP, JsonSerializer.Serialize(new Snapshot(VERSION, Bounces, _earned)));
        File.Move(path + TEMP, path, true);
    }

    internal string Detail(int id, LyricProgress?[] slots)
    {
        var saves = slots.OfType<LyricProgress>();
        if (id is >= FIRST_AREA and <= LAST_AREA) return _Area(id, saves);

        if (id == BOUNCE_GOAL) return string.Format(PROGRESS, Bounces, BOUNCES);

        if (id == ALL_REGULAR) return string.Format(PROGRESS, Enumerable.Range(FIRST, COMPLETE).Count(Has), COMPLETE);

        if (id is > UPGRADES and < STORY)
            return string.Format(PERCENT, saves.Select(save => save.AccuratePercentage).DefaultIfEmpty().Max());

        if (id < RINGS || id > UPGRADES || !saves.Any()) return string.Empty;

        int index = Math.Max(FIRST_GOAL, id - ALL_RINGS + FIRST_GOAL);
        var goal = saves.Select(save => save.Goals[index]).MaxBy(value => value.Count);
        var target = id == RINGS ? RING_THRESHOLD : goal.Target;
        return string.Format(PROGRESS, Math.Min(goal.Count, target), target);
    }

    private static string _Area(int id, IEnumerable<LyricProgress> saves)
    {
        var best = saves.SelectMany(save => save.Areas).Where(area => area.Id == id)
            .OrderBy(area => area.Crowns.Remaining + area.Shinies.Remaining + area.Chests.Remaining).FirstOrDefault();
        return best.Id == id ? string.Format(AREA, best.Crowns.Count, best.Crowns.Target, best.Shinies.Count,
            best.Shinies.Target, best.Chests.Count, best.Chests.Target) : string.Empty;
    }
}
