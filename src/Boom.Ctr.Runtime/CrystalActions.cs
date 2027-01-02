namespace Boom.Ctr;

internal sealed class CrystalActions(Action<int> earn, Func<int, bool> clearedBeach)
{
    internal const string BEACH = "/Levels/Coast/Beach01/All_Combined.asan.cooked";
    internal const string FORTRESS = "/Levels/Sky/Fortress01/All_Combined.asan.cooked";
    internal const uint GROUND = 0x2C9124, AIR = 0x2C489C, SWITCH = 0x2CA8F8, DIG = 0x2C4ED8;
    internal const uint DASH = 0x2CCB68, UP = 0x2CD288, DOWN = 0x2CFE58, HOMING = 0x2D0E98, HOVER = 0x2CB8F0;
    private const int BREAK = 1, ROBOT = 2, SHIELD = 3, TEAM = 4, SUB = 5, BUTTON = 6, TUNNEL = 7;
    private const int RINGS = 46, BOOMERANG_KILLS = 47, SOLO = 48, FLIGHT = 50;
    private const int EMPTY = 0, TARGET = 12, SLOTS = 3;
    private const uint SONIC = 0, TAILS = 1, RING_TARGET = 500, UNSET = uint.MaxValue;
    private const float FLIGHT_SECONDS = 3;
    private readonly HashSet<int> _earned = [];
    private string? _level;
    private uint _hero, _switchFrom, _attack;
    private float _time, _takeoff;
    private bool _started, _solo, _changed, _digging, _airborne, _flying, _flew, _homingContact;
    private int _kills;

    private void _Earn(int id)
    {
        if (!_earned.Add(id)) return;

        earn(id);
    }

    internal void Load(string? level)
    {
        _earned.Clear();
        _level = level;
        _hero = _switchFrom = _attack = UNSET;
        _time = _takeoff = _kills = EMPTY;
        _started = _solo = _changed = _digging = _airborne = _flying = _flew = _homingContact = false;
    }

    internal void Update(float time, uint rings, int slot)
    {
        if (_level is null || !float.IsFinite(time) || time < EMPTY) return;

        if (time < _time) Load(_level);
        _time = time;
        if (time <= EMPTY) return;

        if (!_started)
        {
            _started = true;
            _solo = _level == BEACH && slot is >= EMPTY and < SLOTS && clearedBeach(slot);
        }

        if (rings is >= RING_TARGET and < UNSET) _Earn(RINGS);
        _flew = _flew || _flying && time - _takeoff >= FLIGHT_SECONDS;
    }

    internal void Enter(uint hero, uint state)
    {
        if (_level is null) return;

        if (state == SWITCH && _switchFrom == UNSET) _switchFrom = hero;
        if (_switchFrom != UNSET && _switchFrom != hero)
        {
            _changed = true;
            _switchFrom = UNSET;
        }
        else if (_hero != hero) _changed = false;

        _hero = hero;
        if (hero != SONIC || state == SWITCH) _solo = false;
        if (_digging && state is GROUND or AIR) _Earn(TUNNEL);
        _digging = state == DIG;
        if (state == AIR)
        {
            if (!_airborne) _takeoff = _time;
            _airborne = true;
            return;
        }

        _airborne = false;
        _attack = UNSET;
        _flying = false;
        if (!_digging) return;

        Ability();
    }

    internal void AirMove(uint hero, uint move)
    {
        if (_level is null || _hero != hero) return;

        _attack = move;
        var hover = hero == TAILS && move == HOVER;
        _flying = _flying || hover;
        if (!hover && (hero != SONIC || move is not (DASH or UP or DOWN))) return;

        Ability();
    }

    internal void Ability()
    {
        if (!_changed) return;

        _Earn(TEAM);
    }

    internal void BeginEnemyEvent() => _homingContact = _attack == HOMING;

    internal void Destroy(bool enemy, bool boomerang, bool inEnemyEvent = false)
    {
        if (_level is null) return;

        if (boomerang)
        {
            if (enemy && ++_kills >= TARGET) _Earn(BOOMERANG_KILLS);
            return;
        }

        if (enemy && (_attack == HOMING || (inEnemyEvent && _homingContact))) _Earn(ROBOT);
        if (enemy || _hero != SONIC || _attack is not (DASH or UP or DOWN)) return;

        _Earn(BREAK);
    }

    internal void Shield()
    {
        if (_level is null) return;

        _Earn(SHIELD);
    }

    internal void Button()
    {
        if (_level is null) return;

        Ability();
        _Earn(BUTTON);
    }

    internal void SeaFox()
    {
        if (_level is null) return;

        Ability();
        _Earn(SUB);
    }

    internal void Finish()
    {
        if (_started && _solo && _hero == SONIC) _Earn(SOLO);
        if (_started && _level == FORTRESS && _flew) _Earn(FLIGHT);
        Load(null);
    }
}
