using System.Buffers.Binary;

namespace Boom.Launcher;

internal sealed class FireAwards(int[] earned, string[] details)
{
    internal int[] Earned { get; } = earned;
    internal string[] Details { get; } = details;
}

internal static class FireProgress
{
    private readonly record struct Result(int Id, bool Complete, bool Perfect, int Hammers, int Junk, int Cards, uint Rings);

    private sealed class AwardList
    {
        private readonly HashSet<int> _earned = [];
        private readonly int[] _best = new int[COUNT];
        private readonly string[] _details = Enumerable.Repeat(string.Empty, COUNT).ToArray();

        internal FireAwards Build() => new(_earned.Order().ToArray(), _details);

        internal void Read(byte[] data, int slot)
        {
            int start = HEADER + slot * SLOT_SIZE;
            if (data[start + CREATED] != SET) return;

            float percentage = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(start + PERCENTAGE));
            if (!float.IsFinite(percentage) || percentage < EMPTY || percentage > SET) return;

            var results = Enumerable.Range(FIRST, RECORDS).Select(index => _Result(data, start + LEVELS + index * STRIDE))
                .OfType<Result>().OrderBy(result => result.Id).ToArray();
            if (results.Select(result => result.Id).Distinct().Count() != RECORDS) return;

            var stages = results.Take(MAIN_COUNT).ToArray();
            var rooms = results.TakeLast(MAIN_COUNT).ToArray();
            _earned.UnionWith(results.Where(result => result.Id < FIRST_ROOM && result.Complete).Select(result => result.Id));
            Array.ForEach(Enumerable.Range(FIRST, MAIN_COUNT).ToArray(), index => _Collect(stages[index], rooms[index]));
            int upgrades = Enumerable.Range(FIRST, UPGRADES).Count(index => _Word(data, start + WORKSHOP + index * WORD_SIZE) != EMPTY);
            _Collectibles(data, start, results, rooms, upgrades);
            _Milestones(results, stages, rooms);
            _Completion(percentage, results, upgrades);
        }

        private void _Collect(Result stage, Result room)
        {
            int count = stage.Hammers + stage.Junk + room.Cards;
            if (count == COLLECTION_GOAL) _earned.Add(room.Id);

            _Detail(room.Id, count, string.Format(COLLECTION, stage.Hammers, stage.Junk, PARTS, room.Cards));
        }

        private void _Collectibles(byte[] data, int start, Result[] results, Result[] rooms, int upgrades)
        {
            if (results.Any(result => result.Hammers > EMPTY)) _earned.Add(FIRST_HAMMER);
            if (results.Any(result => result.Junk > EMPTY)) _earned.Add(FIRST_JUNK);
            if (results.Any(result => result.Cards > EMPTY)) _earned.Add(FIRST_CARD);
            if (rooms.Any(room => room.Complete)) _earned.Add(FIRST_CHALLENGE);
            if (_Word(data, start + RAGNIUM) > EMPTY || upgrades > EMPTY) _earned.Add(FIRST_RAGNIUM);
            if (BitHelper.Mask(_Word(data, start + HAMMER_CASE), RAGNIUM_HAMMER) != EMPTY) _earned.Add(FINAL_HAMMER);
            if (!results.Any(result => result.Rings is >= RING_TARGET and <= int.MaxValue)) return;

            _earned.Add(RING_AWARD);
        }

        private void _Milestones(Result[] results, Result[] stages, Result[] rooms)
        {
            _Progress(MAIN_AWARD, MAIN_LABEL, stages.Count(stage => stage.Complete), MAIN_COUNT);
            _Progress(ROOM_AWARD, ROOM_LABEL, rooms.Count(room => room.Complete), MAIN_COUNT);
            _Progress(BOSS_AWARD, BOSS_LABEL, results.Count(result =>
                result.Id is >= FIRST_BOSS and < FIRST_HOVERCRAFT && result.Complete), BOSSES);
            _Progress(RACE_AWARD, RACE_LABEL, results.Count(result =>
                result.Id is >= FIRST_RACE and < FIRST_RIVAL && result.Complete), RACES);
            _Progress(CARD_AWARD, CARD_LABEL, results.Sum(result => result.Cards), CARDS);
            _Progress(HAMMER_AWARD, HAMMER_LABEL, stages.Sum(stage => stage.Hammers), TOTAL_PARTS);
            _Progress(JUNK_AWARD, JUNK_LABEL, stages.Sum(stage => stage.Junk), TOTAL_PARTS);
            _Progress(ALL_NODES, NODE_LABEL, results.Count(result => result.Complete), RECORDS);
            _Progress(PERFECT_MAIN, PERFECT_LABEL, stages.Count(stage => stage.Perfect), MAIN_COUNT);
        }

        private void _Completion(float percentage, Result[] results, int upgrades)
        {
            const int scale = 100;
            const float incomplete = 99.99f;
            int perfect = results.Count(result => result.Perfect);
            if (percentage == SET && (perfect != RECORDS || upgrades != UPGRADES || results.Sum(result => result.Cards) != CARDS ||
                results.Sum(result => result.Hammers) != TOTAL_PARTS || results.Sum(result => result.Junk) != TOTAL_PARTS)) return;

            if (percentage == SET) _earned.Add(FULL_PROGRESS);

            var display = percentage == SET ? scale : Math.Min(percentage * scale, incomplete);
            _Detail(FULL_PROGRESS, (int)(display * scale), string.Format(PERCENT, display, perfect, RECORDS));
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

    internal const string FILE_NAME = "game_save.dat";
    private const int EMPTY = 0, FIRST = 0, SET = 1, COUNT = 100, WORD_SIZE = sizeof(uint);
    private const int HEADER = 8, SLOTS = 3, SLOT_SIZE = 0x17F0, LENGTH = HEADER + SLOTS * SLOT_SIZE, CREATED = 0x17EC;
    private const int PERCENTAGE = 0x18, RAGNIUM = 0x28, HAMMER_CASE = 0x17B8, WORKSHOP = 0x17C0, UPGRADES = 11;
    private const int LEVELS = 0x54, STRIDE = 0x50, RECORDS = 74, COLLECTED = 0xC, AVAILABLE = 0x10;
    private const int HAMMERS = 0x14, JUNK = 0x18, RINGS = 0x1C, UNLOCKED = 0x48, CLEARED = 0x4B, PERFECT = 0x4E;
    private const int FIRST_HAMMER = 6, FIRST_JUNK = 7, FIRST_CARD = 8, FIRST_RAGNIUM = 9, FIRST_CHALLENGE = 10;
    private const int FIRST_STAGE = 11, FIRST_BOSS = 31, FIRST_HOVERCRAFT = 35, THIRD_SUB = 43, FIRST_TUBE = 47;
    private const int FIRST_RACE = 53, FIRST_RIVAL = 59, FIRST_ROOM = 65;
    private const int MAIN_AWARD = 85, ROOM_AWARD = 86, BOSS_AWARD = 87, RACE_AWARD = 88;
    private const int CARD_AWARD = 89, HAMMER_AWARD = 90, JUNK_AWARD = 91, ALL_NODES = 92, PERFECT_MAIN = 93;
    private const int FULL_PROGRESS = 94, RING_AWARD = 99, FINAL_HAMMER = 100;
    private const int MAIN_COUNT = 20, BOSSES = 4, RACES = 6, CARDS = 36, PARTS = 3, DOUBLE_CARDS = 2;
    private const int TOTAL_PARTS = MAIN_COUNT * PARTS, COLLECTION_GOAL = PARTS + PARTS + SET;
    private const uint RAGNIUM_HAMMER = 0x40, RING_TARGET = 200;
    private const string COLLECTION = "Hammer {0}/{2}   Junk {1}/{2}   Card {3}/1", PROGRESS = "{0} {1}/{2}";
    private const string PERCENT = "{0:0.00}%   Perfect {1}/{2}", MAIN_LABEL = "Stages", ROOM_LABEL = "Challenge rooms";
    private const string BOSS_LABEL = "Bosses", RACE_LABEL = "Bot races", CARD_LABEL = "Trading cards";
    private const string HAMMER_LABEL = "Hammer parts", JUNK_LABEL = "Junk parts", NODE_LABEL = "Nodes", PERFECT_LABEL = "Perfect stages";
    private static readonly uint[] STAGES =
    [
        0xFF01B62A, 0x33E7F16B, 0x68CE2CAC, 0x9DB467ED,
        0xA1727E5D, 0xD658B99E, 0x0B3EF4DF, 0x40253020,
        0x8B5B53BC, 0xC0418EFD, 0xF527CA3E, 0x2A0E057F,
        0x0796649D, 0x3C7C9FDE, 0x7162DB1F, 0xA6491660,
        0x5DE843CD, 0x92CE7F0E, 0xC7B4BA4F, 0xFC9AF590,
        0x9DBD79D6, 0x7A25FAE8, 0xD3E05789, 0xA60AB8AE,
        0xEAEDC4BB, 0x1FD3FFFC, 0x54BA3B3D, 0x89A0767E, 0xBE86B1BF, 0xF36CED00,
        0x2A7E37C0, 0x5F647301, 0x944AAE42, 0xC930E983, 0xFE1724C4, 0x32FD6005,
        0x291A30DB, 0x5E006C1C, 0x92E6A75D, 0xC7CCE29E, 0xFCB31DDF, 0x31995920,
        0xAFF7231B, 0xE4DD5E5C, 0x19C3999D, 0x4EA9D4DE, 0x8390101F, 0xB8764B60,
        0xED5C86A1, 0x2242C1E2, 0x5728FD23, 0xE2F214B9, 0x17D84FFA, 0x4CBE8B3B
    ];
    private static readonly Dictionary<uint, int> IDS = STAGES.Concat(STAGES.Take(MAIN_COUNT).Select(key => key + SET))
        .Select((key, index) => (key, index)).ToDictionary(entry => entry.key, entry => entry.index + FIRST_STAGE);

    internal static FireAwards Awards(string? folder) => ReadAwards(folder) ?? new AwardList().Build();

    internal static FireAwards? ReadAwards(string? folder)
    {
        if (folder == null) return null;

        try
        {
            using var stream = File.OpenRead(Path.Combine(folder, FILE_NAME));
            if (stream.Length != LENGTH) return null;

            var data = new byte[LENGTH];
            stream.ReadExactly(data);
            if (_Word(data, FIRST) != CrystalProgress.Checksum(data)) return null;

            var awards = new AwardList();
            Array.ForEach(Enumerable.Range(FIRST, SLOTS).ToArray(), slot => awards.Read(data, slot));
            return awards.Build();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private static uint _Word(byte[] data, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset));

    private static int _CardTarget(int id) => id switch
    {
        >= FIRST_ROOM => SET,
        >= THIRD_SUB and < FIRST_TUBE => DOUBLE_CARDS,
        >= FIRST_HOVERCRAFT and < THIRD_SUB => SET,
        _ => EMPTY
    };

    private static Result? _Result(byte[] data, int start)
    {
        if (!IDS.TryGetValue(_Word(data, start), out int id)) return null;

        int parts = id < FIRST_BOSS ? PARTS : EMPTY;
        uint hammer = _Word(data, start + HAMMERS), junk = _Word(data, start + JUNK);
        uint cards = _Word(data, start + COLLECTED), goal = _Word(data, start + AVAILABLE);
        if (hammer > parts || junk > parts || cards > goal || goal != _CardTarget(id)) return null;

        int flag = id is >= FIRST_RIVAL and < FIRST_ROOM ? UNLOCKED : CLEARED;
        if (data[start + flag] > SET || data[start + PERFECT] > SET) return null;

        bool complete = data[start + flag] == SET;
        return new(id, complete, complete && data[start + PERFECT] == SET,
            (int)hammer, (int)junk, (int)cards, _Word(data, start + RINGS));
    }
}
