using Boom.Formats.Wiiu;

namespace Boom.Wiiu;

internal sealed class SplitRoute
{
    private const string LEVELS = "/content/sonic_crytek/levels/", STREAM = ".wiiu.stream";
    private const string PLANT = LEVELS + "level06_oceanwaterfall" + STREAM;
    private const string HUMAN_COUNT = "GetHumanCount__15CBrbAICompanionSFv";
    private const string CLEAR = "Cleanup_FollowCount__15CBrbAICompanionFv";
    private const string DEATH = "StateEnter_Death__15CBrbAICompanionF17BRBCharacterState";
    private const uint COUNT_ADDRESS = 0x031F57B0, CLEAR_ADDRESS = 0x031F6E60, DEATH_ADDRESS = 0x03285C94;
    private const int COUNT_SIZE = 76, CLEAR_SIZE = 12, DEATH_SIZE = 936;
    private const uint ROSTER = 0x114707A4, WORD = 4, TAILS = WORD, KNUCKLES = 2 * WORD, AMY = 3 * WORD;
    private const uint SONIC_ENTITY = 0x10918DD0, AMY_ENTITY = 0x10919670;
    private const uint ENTITY = 8, X = 40, Y = 44, Z = 48, STATE = 6984, HUMAN = 7184, LOCK = 7196;
    private const uint PULLING = 44, RELEASING = 46;
    private const uint RESPAWNING = 11, STOP = 1, FREE = 0;
    private const int ONE_PLAYER = 1;
    private const float LEVER_X = 1118, LEVER_Y = 616, FLOOR = 68, REACH = 12, HEIGHT = 3;
    private readonly bool _supported;
    private readonly Lock _gate = new();
    private volatile bool _plant;
    private uint _sonic, _amy;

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
            _sonic = _amy = FREE;
            _plant = path.Equals(PLANT, StringComparison.OrdinalIgnoreCase);
        }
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
        if (!_plant) return;

        lock (_gate)
        {
            if (_plant) _Update();
        }
    }

    private void _Update()
    {
        var sonic = M.R32(ROSTER);
        var tails = M.R32(ROSTER + TAILS);
        var knuckles = M.R32(ROSTER + KNUCKLES);
        var amy = M.R32(ROSTER + AMY);
        if (!_Valid(sonic, LOCK + WORD) || !_Valid(amy, LOCK + WORD) ||
            !_Valid(tails, LOCK + WORD) || !_Valid(knuckles, LOCK + WORD) ||
            M.R32(sonic + ENTITY) != SONIC_ENTITY || M.R32(amy + ENTITY) != AMY_ENTITY ||
            M.R32(tails + LOCK) != STOP || M.R32(knuckles + LOCK) != STOP ||
            M.R8(tails + HUMAN) != FREE || M.R8(knuckles + HUMAN) != FREE ||
            M.R8(sonic + HUMAN) + M.R8(amy + HUMAN) != ONE_PLAYER)
        {
            _sonic = _amy = FREE;
            return;
        }

        if (_sonic != sonic || _amy != amy)
        {
            _sonic = _amy = FREE;
            if (M.R32(sonic + LOCK) == STOP && M.R32(amy + LOCK) == STOP && _AtLever(sonic, SONIC_ENTITY) && _AtLever(amy, AMY_ENTITY))
            {
                _sonic = sonic;
                _amy = amy;
            }

            return;
        }

        _KeepLock(sonic);
        _KeepLock(amy);
    }
}
