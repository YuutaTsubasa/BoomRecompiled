using System.Text.Json;

namespace Boom.Launcher;

internal readonly record struct HandheldSet(Achievement[] Items, int Completion, string Setting, string FileName, string FontRoot)
{
    internal static readonly HandheldSet CRYSTAL = new(CrystalAchievement.ALL, CrystalAchievement.ALL_REGULAR,
        "BOOM_CRYSTAL_ACHIEVEMENTS", "sc.achievements", "BOOM_CRYSTAL_FONT_ROOT");
    internal static readonly HandheldSet FIRE = new(FireAchievement.ALL, FireAchievement.ALL_REGULAR,
        "BOOM_FIRE_ACHIEVEMENTS", "fi.achievements", "BOOM_FIRE_FONT_ROOT");
}

internal sealed class HandheldRecord
{
    private readonly record struct Snapshot(int Version, Dictionary<int, long> Earned);
    private const int FIRST = 1, EMPTY = 0, VERSION = 1, SIZE = 16384;
    private readonly HandheldSet _set;
    private int _goals => _set.Completion - FIRST;
    private const string TEMP = ".tmp", GATE = ".lock", COUNT = "{0} / {1}";
    private readonly Dictionary<int, long> _earned;
    internal bool Has(int id) => _earned.ContainsKey(id);
    internal string Progress => string.Format(COUNT, Enumerable.Range(FIRST, _goals).Count(Has), _goals);

    private HandheldRecord(HandheldSet set, Dictionary<int, long>? earned = null)
    {
        _set = set;
        _earned = earned ?? [];
    }

    private bool _Valid(int id) => id >= FIRST && id <= _set.Items.Length;

    private HandheldRecord _Read(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists) return this;

        if (file.Length > SIZE) throw new InvalidDataException();

        var data = JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(path));
        if (data.Version != VERSION || data.Earned == null || !data.Earned.Keys.All(_Valid))
            throw new InvalidDataException();

        return new(_set, data.Earned);
    }

    internal static bool Update(HandheldSet set, string path, int[] ids, bool clear, out HandheldRecord record, out int[] added)
    {
        record = new(set);
        added = [];
        try
        {
            if (!File.Exists(path) && ids.Length == EMPTY) return true;

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var gate = File.Open(path + GATE, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
            var current = clear ? record : record._Read(path);
            var earned = current._Merge(ids);
            if (clear || earned.Length != EMPTY)
            {
                File.WriteAllText(path + TEMP, JsonSerializer.Serialize(new Snapshot(VERSION, current._earned)));
                File.Move(path + TEMP, path, true);
            }

            record = current;
            added = earned;
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            return false;
        }
    }

    private int[] _Merge(int[] ids)
    {
        var time = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var added = new List<int>();
        Array.ForEach(ids, id =>
        {
            if (_Valid(id) && id != _set.Completion && _earned.TryAdd(id, time)) added.Add(id);
        });
        if (Enumerable.Range(FIRST, _goals).All(Has) && _earned.TryAdd(_set.Completion, time))
            added.Add(_set.Completion);

        return added.ToArray();
    }
}
