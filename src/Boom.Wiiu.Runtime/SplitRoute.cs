using Boom.Formats.Wiiu;

namespace Boom.Wiiu;

internal sealed class SplitRoute
{
    private enum Route { None, Plant, Pit }

    private const string LEVELS = "/content/sonic_crytek/levels/", STREAM = ".wiiu.stream";
    private const string PLANT = LEVELS + "level06_oceanwaterfall" + STREAM;
    private const string PIT = LEVELS + "level04_lyricsdigsite" + STREAM;
    private const string HUMAN_COUNT = "GetHumanCount__15CBrbAICompanionSFv";
    private const string CLEAR = "Cleanup_FollowCount__15CBrbAICompanionFv";
    private const string DEATH = "StateEnter_Death__15CBrbAICompanionF17BRBCharacterState";
    private const uint COUNT_ADDRESS = 0x031F57B0, CLEAR_ADDRESS = 0x031F6E60, DEATH_ADDRESS = 0x03285C94;
    private const int COUNT_SIZE = 76, CLEAR_SIZE = 12, DEATH_SIZE = 936;
    private const uint ROSTER = 0x114707A4, WORD = 4, TAILS = WORD, KNUCKLES = 2 * WORD, AMY = 3 * WORD;
    private const uint SONIC_ENTITY = 0x10918DD0, AMY_ENTITY = 0x10919670;
    private const uint PIT_SONIC = 0x1094B440, PIT_KNUCKLES = 0x1094BA00, DYING = 10;
    private const float BRIDGE_X = 411, BRIDGE_Y = 891, BRIDGE_Z = 247, BRIDGE_REACH = 8;
    private const uint ENTITY = 8, X = 40, Y = 44, Z = 48, STATE = 6984, HUMAN = 7184, LOCK = 7196;
    private const uint PULLING = 44, RELEASING = 46;
    private const uint RESPAWNING = 11, STOP = 1, FREE = 0;
    private const int ONE_PLAYER = 1;
    private const float LEVER_X = 1118, LEVER_Y = 616, FLOOR = 68, REACH = 12, HEIGHT = 3;
    private readonly bool _supported;
    private readonly Lock _gate = new();
    private volatile Route _route;
    private uint _sonic, _partner;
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
            _route = path.Equals(PLANT, StringComparison.OrdinalIgnoreCase)
                ? Route.Plant
                : path.Equals(PIT, StringComparison.OrdinalIgnoreCase)
                    ? Route.Pit
                    : Route.None;
        }
    }

    private void _Reset()
    {
        _sonic = _partner = FREE;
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

    private static bool _Valid(uint address, uint bytes) =>
        address >= Runtime.DEFAULT_HEAP_START && address <= Runtime.DEFAULT_HEAP_END - bytes && address % WORD == 0;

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

    internal void OnInput()
    {
        if (_route == Route.None) return;

        lock (_gate)
        {
            if (_route != Route.None) _Update(_route == Route.Pit);
        }
    }

    private void _TryArm(bool pit, uint sonic, uint partner)
    {
        _Reset();
        if (M.R32(sonic + LOCK) != STOP || M.R32(partner + LOCK) != STOP) return;

        var atSplit = pit
            ? _AtBridge(PIT_SONIC) || _AtBridge(PIT_KNUCKLES)
            : _AtLever(sonic, SONIC_ENTITY) && _AtLever(partner, AMY_ENTITY);
        if (!atSplit) return;

        _sonic = sonic;
        _partner = partner;
    }

    private void _Update(bool pit)
    {
        var sonic = M.R32(ROSTER);
        var tails = M.R32(ROSTER + TAILS);
        var partner = M.R32(ROSTER + (pit ? KNUCKLES : AMY));
        var inactive = M.R32(ROSTER + (pit ? AMY : KNUCKLES));
        if (!_Valid(sonic, LOCK + WORD) || !_Valid(partner, LOCK + WORD) ||
            !_Valid(tails, LOCK + WORD) || !_Valid(inactive, LOCK + WORD) ||
            M.R32(sonic + ENTITY) != (pit ? PIT_SONIC : SONIC_ENTITY) ||
            M.R32(partner + ENTITY) != (pit ? PIT_KNUCKLES : AMY_ENTITY) ||
            M.R32(tails + LOCK) != STOP || M.R32(inactive + LOCK) != STOP ||
            M.R8(tails + HUMAN) != FREE || M.R8(inactive + HUMAN) != FREE ||
            M.R8(sonic + HUMAN) + M.R8(partner + HUMAN) != ONE_PLAYER)
        {
            _Reset();
            return;
        }

        if (_sonic != sonic || _partner != partner)
        {
            _TryArm(pit, sonic, partner);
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
