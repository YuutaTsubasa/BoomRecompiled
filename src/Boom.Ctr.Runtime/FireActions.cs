namespace Boom.Ctr;

internal sealed class FireActions(Action<int> earn)
{
    internal const uint ICE = 1, FIRE = 2;
    internal const uint CHANGE = 0x301300, POUND = 0x30C110;
    internal const uint DASH = 0x303E90, DASH_UP = 0x304854, DASH_DOWN = 0x3085D0;
    private const int FIRST_FIRE = 1, FIRST_ICE = 2, SWITCH = 3, AIR_DASH = 4, BOTH = 5;
    private const int HAMMER = 96, TEAM = 97, ALTERNATE = 98;
    private const int EMPTY = 0, TEAM_SIZE = 5, GOAL = 10;
    private const uint NONE = uint.MaxValue, SONIC = 0, AMY = 1;
    private readonly HashSet<uint> _heroes = [];
    private readonly HashSet<int> _earned = [];
    private uint _hero = NONE, _mode = NONE;
    private bool _switching, _toggle;
    private int _changes;

    internal void Reset()
    {
        _hero = _mode = NONE;
        _switching = _toggle = false;
        _changes = EMPTY;
        _heroes.Clear();
        _earned.Clear();
    }

    private void _Earn(int id)
    {
        if (!_earned.Add(id)) return;

        earn(id);
    }

    internal void Update(uint hero, uint mode, bool toggle)
    {
        if (hero >= TEAM_SIZE) return;

        if (_hero != hero)
        {
            if (_switching && _hero != NONE) _Earn(SWITCH);
            else _heroes.Clear();

            _heroes.Add(hero);
            if (_heroes.Count == TEAM_SIZE) _Earn(TEAM);
            _switching = false;
        }
        else if (_toggle && mode != _mode && mode is FIRE or ICE && _mode is FIRE or ICE)
            _Element(mode);

        _hero = hero;
        _mode = mode;
        _toggle = toggle;
    }

    private void _Element(uint mode)
    {
        _Earn(mode == FIRE ? FIRST_FIRE : FIRST_ICE);
        if (_earned.Contains(FIRST_FIRE) && _earned.Contains(FIRST_ICE)) _Earn(BOTH);
        if (++_changes != GOAL) return;

        _Earn(ALTERNATE);
    }

    internal void Move(uint state)
    {
        if (state == CHANGE) _switching = true;
        if (_hero == AMY && state == POUND) _Earn(HAMMER);
        if (_hero != SONIC || state is not (DASH or DASH_UP or DASH_DOWN)) return;

        _Earn(AIR_DASH);
    }
}
