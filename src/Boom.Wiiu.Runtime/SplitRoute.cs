using Boom.Formats.Wiiu;

namespace Boom.Wiiu;

internal sealed class SplitRoute
{
    private enum Route { None, Plant, Pit, Tomb }
    private readonly record struct Pair(uint Sonic, uint Partner, uint SonicEntity, uint PartnerEntity);

    private const string LEVELS = "/content/sonic_crytek/levels/", STREAM = ".wiiu.stream";
    private const string PLANT = LEVELS + "level06_oceanwaterfall" + STREAM;
    private const string PIT = LEVELS + "level04_lyricsdigsite" + STREAM;
    private const string TOMB = LEVELS + "level01_lyricstomb" + STREAM;
    private const string HUMAN_COUNT = "GetHumanCount__15CBrbAICompanionSFv";
    private const string CLEAR = "Cleanup_FollowCount__15CBrbAICompanionFv";
    private const string DEATH = "StateEnter_Death__15CBrbAICompanionF17BRBCharacterState";
    private const uint COUNT_ADDRESS = 0x031F57B0, CLEAR_ADDRESS = 0x031F6E60, DEATH_ADDRESS = 0x03285C94;
    private const int COUNT_SIZE = 76, CLEAR_SIZE = 12, DEATH_SIZE = 936;
    private const uint ROSTER = 0x114707A4, WORD = 4, TAILS = WORD, KNUCKLES = 2 * WORD, AMY = 3 * WORD;
    private const uint DYING = 10;
    private const float BRIDGE_X = 411, BRIDGE_Y = 891, BRIDGE_Z = 247, BRIDGE_REACH = 8;
    private const uint ENTITY = 8, X = 40, Y = 44, Z = 48, STATE = 6984, HUMAN = 7184, LOCK = 7196;
    private const uint PULLING = 44, RELEASING = 46;
    private const uint RESPAWNING = 11, STOP = 1, FREE = 0;
    private const int ONE_PLAYER = 1;
    private const float LEVER_X = 1118, LEVER_Y = 616, FLOOR = 68, REACH = 12, HEIGHT = 3;
    private const float TUBE_X = 1114, TUBE_Y = 800, TUBE_Z = 77, TUBE_REACH = 3, LANE = 1;
    private readonly bool _supported;
    private readonly Lock _gate = new();
    private volatile Route _route;
    private Pair _active;
    private bool _sonicDied, _knucklesDied;

    internal SplitRoute(IReadOnlyList<RplSymbol> symbols)
    {
        _supported = symbols.Any(s => s.Name == HUMAN_COUNT && s.Value == COUNT_ADDRESS && s.Size == COUNT_SIZE) &&
            symbols.Any(s => s.Name == CLEAR && s.Value == CLEAR_ADDRESS && s.Size == CLEAR_SIZE) &&
            symbols.Any(s => s.Name == DEATH && s.Value == DEATH_ADDRESS && s.Size == DEATH_SIZE);
    }

    internal void Opened(string path)
    {
        if (!_supported || !path.StartsWith(LEVELS, StringComparison.OrdinalIgnoreCase) ||
            !path.EndsWith(STREAM, StringComparison.OrdinalIgnoreCase)) return;

        lock (_gate)
        {
            _Reset();
            const StringComparison match = StringComparison.OrdinalIgnoreCase;
            _route = path switch
            {
                _ when path.Equals(PLANT, match) => Route.Plant,
                _ when path.Equals(PIT, match) => Route.Pit,
                _ when path.Equals(TOMB, match) => Route.Tomb,
                _ => Route.None
            };
        }
    }

    private void _Reset()
    {
        _active = default;
        _sonicDied = _knucklesDied = false;
    }

    private static bool _AtBridge(uint entity) =>
        Math.Abs(M.RF32(entity + X) - BRIDGE_X) <= BRIDGE_REACH &&
        Math.Abs(M.RF32(entity + Y) - BRIDGE_Y) <= BRIDGE_REACH &&
        Math.Abs(M.RF32(entity + Z) - BRIDGE_Z) <= HEIGHT;

    private static bool _StillSplit(uint actor, ref bool died)
    {
        var count = M.R32(actor + LOCK);
        if (count == STOP) { died = false; return true; }

        if (count != FREE) return false;

        var state = M.R32(actor + STATE);
        if (state == DYING) { died = true; return true; }

        return died && state == RESPAWNING;
    }

    private static bool _ValidActor(uint address) =>
        address >= Runtime.DEFAULT_HEAP_START && address <= Runtime.DEFAULT_HEAP_END - (LOCK + WORD) &&
        address % WORD == 0 && M.IsMapped(address, LOCK + WORD);

    private static bool _ValidEntity(uint address) =>
        address >= Runtime.MEM2_BASE && address <= Runtime.DEFAULT_HEAP_START - (Z + WORD) &&
        address % WORD == 0 && M.IsMapped(address, Z + WORD);

    private static bool _AtLever(uint actor, uint entity)
    {
        return M.R32(actor + STATE) is PULLING or RELEASING &&
            Math.Abs(M.RF32(entity + X) - LEVER_X) <= REACH &&
            Math.Abs(M.RF32(entity + Y) - LEVER_Y) <= REACH && Math.Abs(M.RF32(entity + Z) - FLOOR) <= HEIGHT;
    }

    private static void _KeepLock(uint actor)
    {
        if (M.R32(actor + STATE) != RESPAWNING || M.R32(actor + LOCK) != FREE) return;

        M.W32(actor + LOCK, STOP);
    }

    internal bool AtTombTube()
    {
        if (_route != Route.Tomb || !M.IsMapped(ROSTER, WORD)) return false;

        var sonic = M.R32(ROSTER);
        if (!_ValidActor(sonic) || M.R8(sonic + HUMAN) != ONE_PLAYER || M.R32(sonic + LOCK) != STOP) return false;

        var entity = M.R32(sonic + ENTITY);
        return _ValidEntity(entity) && Math.Abs(M.RF32(entity + X) - TUBE_X) <= TUBE_REACH &&
            Math.Abs(M.RF32(entity + Y) - TUBE_Y) <= LANE && Math.Abs(M.RF32(entity + Z) - TUBE_Z) <= TUBE_REACH;
    }

    internal void OnInput()
    {
        if (_route is not (Route.Plant or Route.Pit)) return;

        lock (_gate)
        {
            if (_route is Route.Plant or Route.Pit) _Update(_route == Route.Pit);
        }
    }

    private void _TryArm(bool pit, Pair pair)
    {
        _Reset();
        if (M.R32(pair.Sonic + LOCK) != STOP || M.R32(pair.Partner + LOCK) != STOP ||
            pair.SonicEntity == pair.PartnerEntity || !_ValidEntity(pair.SonicEntity) || !_ValidEntity(pair.PartnerEntity)) return;

        var atSplit = pit
            ? _AtBridge(pair.SonicEntity) || _AtBridge(pair.PartnerEntity)
            : _AtLever(pair.Sonic, pair.SonicEntity) && _AtLever(pair.Partner, pair.PartnerEntity);
        if (!atSplit) return;

        _active = pair;
    }

    private void _Update(bool pit)
    {
        var sonic = M.R32(ROSTER);
        var tails = M.R32(ROSTER + TAILS);
        var partner = M.R32(ROSTER + (pit ? KNUCKLES : AMY));
        var inactive = M.R32(ROSTER + (pit ? AMY : KNUCKLES));
        if (!_ValidActor(sonic) || !_ValidActor(partner) || !_ValidActor(tails) || !_ValidActor(inactive) ||
            M.R32(tails + LOCK) != STOP || M.R32(inactive + LOCK) != STOP ||
            M.R8(tails + HUMAN) != FREE || M.R8(inactive + HUMAN) != FREE ||
            M.R8(sonic + HUMAN) + M.R8(partner + HUMAN) != ONE_PLAYER)
        {
            _Reset();
            return;
        }

        var pair = new Pair(sonic, partner, M.R32(sonic + ENTITY), M.R32(partner + ENTITY));
        if (_active != pair)
        {
            _TryArm(pit, pair);
            return;
        }

        if (pit && (!_StillSplit(sonic, ref _sonicDied) || !_StillSplit(partner, ref _knucklesDied)))
        {
            _Reset();
            return;
        }

        _KeepLock(sonic);
        _KeepLock(partner);
    }
}
