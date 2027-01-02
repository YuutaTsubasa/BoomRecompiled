using Boom.Formats.Wiiu;
using Boom.Launcher;

namespace Boom.Wiiu;

internal sealed class StoryCoop
{
    private enum Area { Other, Hub, Excavation, Stage }
    private const string LEVELS = "/content/sonic_crytek/levels/", STREAM = ".wiiu.stream";
    private const string STAGE = LEVELS + "level", HUB = LEVELS + "hub";
    private const string INTRO = STAGE + "01_lyricstomb" + STREAM;
    private const string EXCAVATION = HUB + "01_excavationsite" + STREAM;
    private const string TITLE = "/content/sonic_crytek/movies/ui/start_press_a_view_bg.bk2";
    private const string COUNT = "GetHumanCount__15CBrbAICompanionSFv";
    private const string CONTROL = "IsPlayerControlled__15CBrbAICompanionCFv";
    private const uint COUNT_ADDRESS = 0x031F57B0, CONTROL_ADDRESS = 0x031F57A8;
    private const int COUNT_SIZE = 76, CONTROL_SIZE = 8;
    private const uint HUMAN = 7184, WORD = 4;
    internal const uint ROSTER = 0x114707A4;
    internal const uint TAILS = ROSTER + WORD, KNUCKLES = TAILS + WORD, AMY = KNUCKLES + WORD;
    private const int NONE = 0, SOLO = 1, PAIR = 2, STABLE_POLLS = 6;
    private readonly bool _supported;
    internal readonly bool RingProbeSupported, PickupProbeSupported, PhysicsProbeSupported, PauseProbeSupported;
    private volatile bool _intro;
    internal bool CanReadRings => RingProbeSupported && _intro;
    private Action<string>? _firstLevel;
    private readonly Lock _gate = new();
    private volatile bool _active;
    private volatile Area _area;
    private volatile LyricPortraits? _portraits;
    private int _changes;

    internal bool Excavating => _area == Area.Excavation;
    internal bool Active => _active;
    internal volatile WindowIcon Icon = WindowIcon.LAUNCHER;
    internal bool SoloScene => _supported && !_active && _area != Area.Other;
    internal RunSpeed Speed => _area switch
    {
        Area.Hub or Area.Excavation => LiveOptions.Current.FasterHub,
        Area.Stage => LiveOptions.Current.FasterStage,
        _ => RunSpeed.Off
    };

    internal StoryCoop(IReadOnlyList<RplSymbol> symbols, Action<string>? firstLevel = null)
    {
        _firstLevel = firstLevel;
        _supported = symbols.Any(s => s.Name == COUNT && s.Value == COUNT_ADDRESS && s.Size == COUNT_SIZE) &&
            symbols.Any(s => s.Name == CONTROL && s.Value == CONTROL_ADDRESS && s.Size == CONTROL_SIZE);
        RingProbeSupported = _supported && LanRingStat.Supported(symbols);
        PickupProbeSupported = LanPickups.REQUESTED && RingProbeSupported && LanPickups.Supported(symbols);
        PhysicsProbeSupported = PickupProbeSupported && LanPhysics.Supported(symbols);
        PauseProbeSupported = PhysicsProbeSupported && LanClock.SupportsPause(symbols);
    }

    internal LyricPortraits.Reader? Opened(string path)
    {
        if (!_supported) return null;

        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        if (!path.Equals(TITLE, comparison) &&
            !(path.StartsWith(LEVELS, comparison) && path.EndsWith(STREAM, comparison))) return null;

        Action<string>? notify = null;
        lock (_gate)
        {
            Icon = WindowIcon.LAUNCHER;
            _area = path switch
            {
                _ when path.Equals(EXCAVATION, comparison) => Area.Excavation,
                _ when path.StartsWith(HUB, comparison) => Area.Hub,
                _ when path.StartsWith(STAGE, comparison) => Area.Stage,
                _ => Area.Other
            };
            _intro = path.Equals(INTRO, comparison);
            _changes = NONE;
            if (_area == Area.Other) _active = false;
            else
            {
                notify = _firstLevel;
                _firstLevel = null;
            }
        }

        notify?.Invoke(path);
        if (_area == Area.Other || _portraits != null || OperatingSystem.IsAndroid() || OperatingSystem.IsIOS()) return null;

        return new(icons => _portraits = icons);
    }

    internal static bool HiddenInPhoto(uint entity, Launcher.HiddenHero hidden)
    {
        const uint id = 8;
        bool Matches(uint slot)
        {
            var actor = M.R32(slot);
            return actor >= Runtime.DEFAULT_HEAP_START && actor < Runtime.DEFAULT_HEAP_END - id &&
                M.IsMapped(actor + id, WORD) && M.R32(actor + id) == entity;
        }

        return hidden switch
        {
            Launcher.HiddenHero.Sonic => Matches(ROSTER),
            Launcher.HiddenHero.Tails => Matches(TAILS),
            Launcher.HiddenHero.Knuckles => Matches(KNUCKLES),
            Launcher.HiddenHero.Amy => Matches(AMY),
            Launcher.HiddenHero.Team => Matches(ROSTER) || Matches(TAILS) || Matches(KNUCKLES) || Matches(AMY),
            _ => false
        };
    }

    internal static bool HumanHero(uint actor) =>
        (actor == M.R32(ROSTER) || actor == M.R32(TAILS) || actor == M.R32(KNUCKLES) || actor == M.R32(AMY)) &&
        _Human(actor) == SOLO;

    internal bool KeepKnucklesAttack(uint actor, uint caller)
    {
        const uint hudResetReturn = 0x0306EBA4, state = 0x1B48, attacking = 7;
        const uint currentMove = 0x17EC, risingAttack = 0x9970D617;
        const uint actorBytes = HUMAN + sizeof(byte);
        if (!_supported || caller != hudResetReturn || !M.IsMapped(KNUCKLES, WORD) ||
            actor != M.R32(KNUCKLES) || !M.IsMapped(actor, actorBytes) ||
            _Human(actor) != SOLO || M.R32(actor + state) != attacking) return false;

        var move = M.R32(actor + currentMove);
        return M.IsMapped(move, WORD) && M.R32(move) == risingAttack;
    }

    private static uint _FirstPad()
    {
        const uint manager = 0x106814B4, first = 12;
        if (!M.IsMapped(manager, WORD)) return NONE;

        var address = M.R32(manager);
        return address != NONE && M.IsMapped(address, first + WORD) ? M.R32(address + first) : NONE;
    }

    private int? _Players()
    {
        const uint input = 0x1AD4;
        var portraits = _portraits;
        var pad = portraits == null ? NONE : _FirstPad();
        WindowIcon? primary = null, single = null;
        int humans = NONE;
        int? Read(uint slot, WindowIcon? icon)
        {
            var actor = M.R32(slot);
            var human = _Human(actor);
            if (human != SOLO) return human;

            humans++;
            single = icon;
            if (pad != NONE && M.IsMapped(actor + input, WORD) && M.R32(actor + input) == pad) primary = icon;
            return human;
        }

        var players = Read(ROSTER, portraits?.Sonic) + Read(TAILS, portraits?.Tails) +
            Read(KNUCKLES, portraits?.Knuckles) + Read(AMY, portraits?.Amy);
        Icon = (humans == SOLO ? single : primary) ?? WindowIcon.LAUNCHER;
        return players;
    }

    internal bool HasRoster => _supported && _area != Area.Other &&
        (_Human(M.R32(ROSTER)) != null || _Human(M.R32(TAILS)) != null ||
         _Human(M.R32(KNUCKLES)) != null || _Human(M.R32(AMY)) != null);

    internal uint[]? ReplayHeroes()
    {
        const uint state = 0x1B48, speed = 0x161C, missing = uint.MaxValue, actorBytes = HUMAN + sizeof(byte);
        if (!_supported || _area == Area.Other) return null;

        static uint[] Sample(uint slot)
        {
            var actor = M.R32(slot);
            if (_Human(actor) is not { } human || !M.IsMapped(actor, actorBytes))
                return [missing, missing, missing];

            return [(uint)human, M.R32(actor + state), M.R32(actor + speed)];
        }

        return [.. Sample(ROSTER), .. Sample(TAILS), .. Sample(KNUCKLES), .. Sample(AMY)];
    }

    private static int? _Human(uint actor)
    {
        if (actor < Runtime.DEFAULT_HEAP_START || actor >= Runtime.DEFAULT_HEAP_END - HUMAN ||
            actor % WORD != NONE) return null;

        const uint flagSize = sizeof(byte);
        if (!M.IsMapped(actor + HUMAN, flagSize)) return null;

        var human = M.R8(actor + HUMAN);
        return human <= SOLO ? human : null;
    }

    internal void OnInput()
    {
        if (!_supported) return;

        lock (_gate)
        {
            if (_area == Area.Other) return;

            var players = _Players();
            if (players != (_active ? SOLO : PAIR)) _changes = NONE;
            else if (++_changes >= STABLE_POLLS)
            {
                _active = players == PAIR;
                _changes = NONE;
            }
        }
    }
}
