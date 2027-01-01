using System.Buffers.Binary;
using System.Numerics;

namespace Boom.Launcher;

internal sealed class CrystalAwards(int[] earned, string[] details, bool[] beachCleared, float[] raceTimes)
{
    internal int[] Earned { get; } = earned;
    internal string[] Details { get; } = details;
    internal bool[] BeachCleared { get; } = beachCleared;
    internal float[] RaceTimes { get; } = raceTimes;

    internal bool Improved(CrystalAwards previous) =>
        RaceTimes.Zip(previous.RaceTimes).Any(pair => pair.First > 0 && pair.First < pair.Second);
}

internal static partial class CrystalProgress
{
    private readonly record struct Level(uint Key, int Clear, int Mastery = EMPTY);

    private readonly record struct Result(Level Level, bool Clear, bool Gold, int Pieces, int Shards, uint Rings, float Time)
    {
        internal bool Mastered => Pieces == PIECE_GOAL && Shards == SHARD_GOAL;
        internal int Badges => Convert.ToInt32(Clear) + Convert.ToInt32(Pieces == PIECE_GOAL) + Convert.ToInt32(Shards == SHARD_GOAL);
    }

    private sealed class AwardList
    {
        private readonly HashSet<int> _earned = [];
        private readonly int[] _best = new int[COUNT];
        private readonly string[] _details = Enumerable.Repeat(string.Empty, COUNT).ToArray();
        private readonly bool[] _beach = new bool[SLOTS];
        private readonly float[] _times = new float[SLOTS * RACE_KEYS.Length];

        internal CrystalAwards Build() => new(_earned.Order().ToArray(), _details, _beach, _times);

        internal void Read(byte[] data, int slot)
        {
            int start = HEADER + slot * SLOT_SIZE;
            if (data[start + CREATED] != SET) return;

            var results = Enumerable.Range(FIRST, RECORDS).Select(index => _Result(data, start + index * STRIDE))
                .OfType<Result>().ToArray();
            if (results.Select(result => result.Level.Key).Distinct().Count() != RECORDS) return;

            _beach[slot] = results.Single(result => result.Level.Key == BEACH).Clear;
            Array.ForEach(results, result => _Stage(result, slot));
            _Progress(MASTERY, MASTERED, results.Count(result => result.Mastered), ADVENTURES);
            _Progress(GOLD_RACES, RACES, results.Count(result => result.Gold && RACE_KEYS.Contains(result.Level.Key)), RACE_KEYS.Length);
            _Progress(TUNNELS, TARGETS, results.Count(result => result.Clear && result.Rings >= RING_GOAL &&
                TUBE_KEYS.Contains(result.Level.Key)), TUBE_KEYS.Length);
            _Progress(ALL_BADGES, BADGE_LABEL, results.Sum(result => result.Badges), BADGES);
            _Progress(GOLD_LEVELS, GOLD_LABEL, results.Count(result => result.Gold), RECORDS);
            _Workshop(data, start, results.Sum(result => result.Shards));
        }

        private void _Stage(Result result, int slot)
        {
            if (result.Clear) _earned.Add(result.Level.Clear);
            int race = Array.IndexOf(RACE_KEYS, result.Level.Key);
            if (race >= FIRST) _times[slot * RACE_KEYS.Length + race] = result.Time;

            int id = result.Level.Mastery;
            if (id == EMPTY) return;

            if (result.Pieces > EMPTY) _earned.Add(FIRST_PIECE);
            if (result.Shards > EMPTY) _earned.Add(FIRST_SHARD);
            if (result.Mastered) _earned.Add(id);

            _Detail(id, result.Pieces + result.Shards, string.Format(COLLECTION, result.Pieces, PIECE_GOAL, result.Shards, SHARD_GOAL));
        }

        private void _Workshop(byte[] data, int start, int shards)
        {
            int toys = BitOperations.PopCount(_Word(data, start + TOYS)) +
                BitOperations.PopCount(BitHelper.Mask(_Word(data, start + TOYS + WORD_SIZE), TOY_MASK));
            if (toys > EMPTY) _earned.Add(FIRST_TOY);

            _Progress(ALL_TOYS, TOY_LABEL, toys, TOY_COUNT);
            _Progress(ASSEMBLY, BLUEPRINTS, BitOperations.PopCount((uint)data[start + ASSEMBLED]), ADVENTURES);
            uint given = _Word(data, start + SHARDS_GIVEN);
            if (given > shards || given == TOTAL_SHARDS && data[start + CRYSTAL_RESTORED] != SET) return;

            _Progress(RESTORATION, GIVEN, (int)given, TOTAL_SHARDS);
        }

        private void _Progress(int id, string label, int count, int target)
        {
            if (count == target) _earned.Add(id);

            _Detail(id, count, string.Format(PROGRESS, label, count, target));
        }

        private void _Detail(int id, int count, string detail)
        {
            int index = id - SET;
            if (count < _best[index]) return;

            _best[index] = count;
            _details[index] = detail;
        }
    }

    private const int WORD_SIZE = sizeof(uint), COUNT = 50, FIRST_PIECE = 8, FIRST_SHARD = 9, FIRST_TOY = 10;
    private const int MASTERY = 37, ASSEMBLY = 38, RESTORATION = 39, GOLD_RACES = 40, TUNNELS = 41;
    private const int ALL_BADGES = 42, ALL_TOYS = 43, GOLD_LEVELS = 44;
    private const int SHARDS_GIVEN = 0x20, CRYSTAL_RESTORED = 0x48, TOYS = 0x1458, ASSEMBLED = 0x1460;
    private const int SHARDS = 0x12C, PIECES = 0x130, RINGS = 0x134, BEST_TIME = 0x138, GOLD = 0x170;
    private const int PIECE_GOAL = 6, SHARD_GOAL = 5, TOY_COUNT = 61, BADGES = 34, RING_GOAL = 250;
    private const int ADVENTURES = 8, TOTAL_SHARDS = SHARD_GOAL * ADVENTURES;
    private const uint TOY_MASK = 0x1FFFFFFF, BEACH = 0x1CCD2A84, SHADOW = 0x28890A4A;
    private const string COLLECTION = "Blueprint pieces {0}/{1}   Shards {2}/{3}", PROGRESS = "{0} {1}/{2}";
    private const string MASTERED = "Mastered", BLUEPRINTS = "Blueprints", GIVEN = "Shards given", RACES = "Gold races";
    private const string TARGETS = "Ring goals", BADGE_LABEL = "Badges", TOY_LABEL = "Toys", GOLD_LABEL = "Gold levels";

    private static readonly Level[] LEVELS =
    [
        new(BEACH, 11, 29), new(0x20AEBF7E, 12, 30), new(0x9423EB85, 13), new(STICKS, 14),
        new(0xF3A09CE0, 15, 31), new(0x9423EB86, 16), new(0x28890A49, 17, 32), new(SHADOW, 18),
        new(0x9423EB87, 19), new(0x7680E8AC, 20, 33), new(0x9423EB88, 21), new(0x3CE747E4, 22, 34),
        new(METAL_SONIC, 23), new(0x6DD3F66B, 24, 35), new(0x9423EB89, 25), new(0xBEBFB19F, 26, 36),
        new(0x9423EB8A, 27), new(LYRIC, 28)
    ];
    private static readonly uint[] RACE_KEYS = [STICKS, SHADOW, METAL_SONIC];
    private static readonly uint[] TUBE_KEYS = [0x9423EB85, 0x9423EB86, 0x9423EB87, 0x9423EB88, 0x9423EB89, 0x9423EB8A];

    internal static CrystalAwards Awards(string? folder) => ReadAwards(folder) ?? new AwardList().Build();

    internal static CrystalAwards? ReadAwards(string? folder)
    {
        if (folder == null || _Open(folder) is not { } data) return null;

        var awards = new AwardList();
        Array.ForEach(Enumerable.Range(FIRST, SLOTS).ToArray(), slot => awards.Read(data, slot));

        return awards.Build();
    }

    private static uint _Word(byte[] data, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset));

    private static Result? _Result(byte[] data, int offset)
    {
        var key = _Word(data, offset + LEVEL_ID);
        var level = LEVELS.FirstOrDefault(item => item.Key == key);
        if (level.Clear == EMPTY || data[offset + CLEARED] > SET || data[offset + GOLD] > SET) return null;

        uint pieces = _Word(data, offset + PIECES), shards = _Word(data, offset + SHARDS);
        if (pieces > PIECE_GOAL || shards > SHARD_GOAL) return null;

        if (level.Mastery == EMPTY && (pieces != EMPTY || shards != EMPTY)) return null;

        bool clear = data[offset + CLEARED] == SET;
        float time = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(offset + BEST_TIME));
        return new(level, clear, clear && data[offset + GOLD] == SET,
            (int)pieces, (int)shards, _Word(data, offset + RINGS), clear && float.IsFinite(time) && time > EMPTY ? time : EMPTY);
    }
}
