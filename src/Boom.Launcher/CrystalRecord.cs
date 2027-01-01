using System.Text.Json;

namespace Boom.Launcher;

internal sealed class CrystalRecord
{
    private readonly record struct Snapshot(int Version, Dictionary<int, long> Earned);
    internal const string SETTING = "BOOM_CRYSTAL_ACHIEVEMENTS", FILE_NAME = "sc.achievements";
    internal const string FONT_ROOT = "BOOM_CRYSTAL_FONT_ROOT";
    private const int FIRST = 1, EMPTY = 0, VERSION = 1, SIZE = 16384;
    private const int GOALS = CrystalAchievement.ALL_REGULAR - FIRST;
    private const string TEMP = ".tmp", GATE = ".lock", COUNT = "{0} / {1}";
    private readonly Dictionary<int, long> _earned;
    internal bool Has(int id) => _earned.ContainsKey(id);
    internal string Progress => string.Format(COUNT, Enumerable.Range(FIRST, GOALS).Count(Has), GOALS);

    private CrystalRecord(Dictionary<int, long>? earned = null) => _earned = earned ?? [];

    private static bool _Valid(int id) => id >= FIRST && id <= CrystalAchievement.ALL.Length;

    private static CrystalRecord _Read(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists) return new();

        if (file.Length > SIZE) throw new InvalidDataException();

        var data = JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(path));
        if (data.Version != VERSION || data.Earned == null || !data.Earned.Keys.All(_Valid))
            throw new InvalidDataException();

        return new(data.Earned);
    }

    internal static bool Update(string path, int[] ids, bool clear, out CrystalRecord record, out int[] added)
    {
        record = new();
        added = [];
        try
        {
            if (!File.Exists(path) && ids.Length == EMPTY) return true;

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var gate = File.Open(path + GATE, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
            var current = clear ? new() : _Read(path);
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
            if (_Valid(id) && id != CrystalAchievement.ALL_REGULAR && _earned.TryAdd(id, time)) added.Add(id);
        });
        if (Enumerable.Range(FIRST, GOALS).All(Has) && _earned.TryAdd(CrystalAchievement.ALL_REGULAR, time))
            added.Add(CrystalAchievement.ALL_REGULAR);

        return added.ToArray();
    }
}
