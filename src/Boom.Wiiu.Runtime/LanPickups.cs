using System.Globalization;
using Boom.Formats.Wiiu;

namespace Boom.Wiiu;

internal sealed class LanPickups(Action<string>? log, bool fixedStep = false, bool traceHeroes = false, LanPhysics? physics = null, bool syncPause = false)
{
    internal readonly record struct Contact(int Tick, uint Owner, uint Offset, string Position, uint Collector, string Source,
        uint Phase, byte Used, uint? Count);

    private const string OPTION = "--probe-pickups";
    internal const uint PLACED = 0x03346760, SPAWNED = 0x0334C95C;
    private const string PLACED_NAME = "ProcessEvent__8CbrbRingFR12SEntityEvent";
    private const string SPAWNED_NAME = "ProcessEvent__24CBRBSpawnableCollectibleFR12SEntityEvent";
    private const uint PLACED_SIZE = 0x644, SPAWNED_SIZE = 0x270;
    private const uint PLACED_TAG = 0x102B2CC0, SPAWNED_TAG = 0x102B3E50;
    private const uint EVENT = 16, TAG = 4, COLLECTOR = 8, PHASE = 12, TYPE = 0x6C, RING = 1;
    private const uint PLACED_USED = 0x51, SPAWNED_USED = 0x77;
    private const uint ENTITY = 8, ID = 8, X = 0x5C, Y = 0x6C, Z = 0x7C, GROUND = 0x1534;
    private const int WORD = sizeof(uint), FLAG = sizeof(byte), MAX_TAG = 64, FIRST = 0;
    private const string ID_SEPARATOR = ":", UNKNOWN = "-", STATIC = "placed", DYNAMIC = "spawned";
    private const string POSE = "[pose-v1] {0} {1} {2} {3} {4}";
    private const string EVENT_LINE = "[pickup-v1] {0} {1} {2} {3} {4} {5} {6} {7} {8} {9}";
    private const string POINT = "{0}:{1:R},{2:R},{3:R}", HERO = "{0}:{1}";
    internal static readonly bool REQUESTED = LanSession.Requested || GameLaunch.Arguments.Contains(OPTION);
    private static readonly CultureInfo CULTURE = CultureInfo.InvariantCulture;
    internal readonly LanClock Clock = new(fixedStep, traceHeroes ? log : null, syncPause, diagnostics: log != null);
    internal readonly LanPhysics? Physics = physics;
    private volatile int _tick;
    private readonly LanDecisions _choices = new();
    internal LanDecisions? Decisions => _tick == FIRST ? null : _choices;

    internal void BeforeDispatch(uint target, uint caller, uint instance, uint flags, double delta)
    {
        if (target == LanPhysics.SET_POSITION && caller == LanPhysics.PLACEMENT) Physics?.Place(_tick, log);
        Clock.Observe(target, instance, flags, delta);
    }

    internal static bool Supported(IReadOnlyList<RplSymbol> symbols) =>
        symbols.Any(s => s.Name == PLACED_NAME && s.Value == PLACED && s.Size == PLACED_SIZE) &&
        symbols.Any(s => s.Name == SPAWNED_NAME && s.Value == SPAWNED && s.Size == SPAWNED_SIZE) && LanClock.Supported(symbols);

    internal void Sample(int tick)
    {
        _tick = tick;
        if (Clock.Sample(tick) is { } sample) log?.Invoke(sample);
        if (tick == FIRST || log == null) return;

        log(string.Format(CULTURE, POSE, tick, _Hero(StoryCoop.ROSTER), _Hero(StoryCoop.TAILS),
            _Hero(StoryCoop.KNUCKLES), _Hero(StoryCoop.AMY)));
    }

    private static bool _Valid(uint address, uint length) =>
        address >= Runtime.DEFAULT_HEAP_START && address < Runtime.DEFAULT_HEAP_END &&
        length <= Runtime.DEFAULT_HEAP_END - address && M.IsMapped(address, length);

    internal static string Companion(uint slot)
    {
        const uint state = 0x1B48, speed = 0x161C;
        const string format = "{0} {1} {2:R}";
        if (!M.IsMapped(slot, WORD)) return UNKNOWN;

        var actor = M.R32(slot);
        return _Valid(actor, state + WORD)
            ? string.Format(CULTURE, format, _Pose(actor), M.R32(actor + state), M.RF32(actor + speed))
            : UNKNOWN;
    }

    private static string _Hero(uint slot)
    {
        if (!M.IsMapped(slot, WORD)) return UNKNOWN;

        var actor = M.R32(slot);
        return _Valid(actor, GROUND + FLAG) ? _Pose(actor) : UNKNOWN;
    }

    private static string _Pose(uint actor) =>
        string.Format(CULTURE, HERO, _Point(actor), M.R8(actor + GROUND));

    private static string _Point(uint owner)
    {
        var entity = M.R32(owner + ENTITY);
        if (entity == FIRST || !M.IsMapped(entity, Z + WORD)) return UNKNOWN;

        return string.Format(CULTURE, POINT, M.R32(entity + ID), M.RF32(entity + X),
            M.RF32(entity + Y), M.RF32(entity + Z));
    }

    private static bool _Matches(uint actual, uint expected)
    {
        if (actual == FIRST || !M.IsMapped(actual, MAX_TAG) || !M.IsMapped(expected, MAX_TAG)) return false;

        var tag = M.Span(expected, MAX_TAG);
        var end = tag.IndexOf((byte)FIRST);
        return end > FIRST && tag[..(end + 1)].SequenceEqual(M.Span(actual, end + 1));
    }

    internal Contact? Observe(uint target, uint owner, uint message)
    {
        var tick = _tick;
        if (log == null || tick == FIRST || target is not (PLACED or SPAWNED) || message == FIRST ||
            !M.IsMapped(message, PHASE + WORD) || M.R32(message) != EVENT) return null;

        var placed = target == PLACED;
        var offset = placed ? PLACED_USED : SPAWNED_USED;
        if (!_Valid(owner, offset + FLAG) || !placed && M.R32(owner + TYPE) != RING ||
            !_Matches(M.R32(message + TAG), placed ? PLACED_TAG : SPAWNED_TAG)) return null;

        var collector = M.R32(message + COLLECTOR);
        return new(tick, owner, offset, _Point(owner), collector, _Source(collector),
            M.R32(message + PHASE), M.R8(owner + offset), LanRingStat.Read()?.Count);
    }

    private static string _Source(uint collector)
    {
        uint[] slots = [StoryCoop.ROSTER, StoryCoop.TAILS, StoryCoop.KNUCKLES, StoryCoop.AMY];
        var prefix = collector.ToString(CULTURE) + ID_SEPARATOR;
        return slots.Select(_Hero).FirstOrDefault(hero => hero.StartsWith(prefix, StringComparison.Ordinal)) ?? UNKNOWN;
    }

    internal void Complete(Contact hit)
    {
        var used = _Valid(hit.Owner, hit.Offset + FLAG) ? M.R8(hit.Owner + hit.Offset).ToString(CULTURE) : UNKNOWN;
        log?.Invoke(string.Format(CULTURE, EVENT_LINE, hit.Tick, hit.Offset == PLACED_USED ? STATIC : DYNAMIC,
            hit.Position, hit.Collector, hit.Phase, hit.Used, used, hit.Count?.ToString(CULTURE) ?? UNKNOWN,
            LanRingStat.Read()?.Count.ToString(CULTURE) ?? UNKNOWN, hit.Source));
    }
}
