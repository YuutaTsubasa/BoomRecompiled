using Boom.Formats.Wiiu;
using System.Numerics;
using static BitHelper;

namespace Boom.Wiiu;

internal sealed partial class LyricActions(Action<int> earn, Action bounce, Func<bool> chefComplete, Func<bool> townRepaired)
{
    private enum Area { Other, Story, Excavation, Village, Facility }
    private enum Hero : uint { Sonic, Tails, Knuckles, Amy }
    private const string LEVELS = "/content/sonic_crytek/levels/", STREAM = ".wiiu.stream";
    private const string STAGE = LEVELS + "level", HUB = LEVELS + "hub", ROAD = LEVELS + "road";
    private const string TITLE = "/content/sonic_crytek/movies/ui/start_press_a_view_bg.bk2";
    private const string EXCAVATION = LEVELS + "hub01_excavationsite" + STREAM;
    private const string VILLAGE = LEVELS + "hub02_seasidevillage" + STREAM;
    private const string FACILITY = LEVELS + "level02_ancientfactorypresent_a" + STREAM;
    private const uint NONE = 0, ROSTER = 0x114707A4, SLOTS = 4, WORD = sizeof(uint), UI_BLOCK = 0x1066CBB0;
    private const uint BYTE = sizeof(byte);
    private const uint ENTITY = 8, ENTITY_ID = 8, X = 0x5C, Y = 0x6C, Z = 0x7C;
    private const uint GROUNDED = 0x1534, THIRD_JUMP = 0x153C, CURRENT_MOVE = 0x17EC, TAG = 0x18, STOMP = 4;
    private const uint FLAGS = 0x1A34, KILL = 0x4000, SOURCE = 0x1A5C, DAMAGE_FLAGS = 0x1A78, THROWN = 0x10000;
    private const uint DAMAGE_OWNER = 0xC, DAMAGE_TYPE = 0x14, BUTT_STOMP = 8;
    private const uint STATE = 0x1B48, TYPE = 0x2074, CUTSCENE = 0x20CE;
    private const uint IDLE = 1, JUMP = 4, GLIDE = 5, FALL = 6, ATTACK = 7;
    private const uint RISE = 0x9970D617, BURROW = 0x0AA688D1, DIVE = 0xF0098E9A, UPPERCUT = 0xD2416870;
    private const uint STOMP_IMPACT = 0x19DA0A41, HOMING = 0xE91DE0A7, AIR_DASH = 0x9FEE5DCB;
    private const uint TARGETED_HOMING = 0x4CF31109, TARGETED_IMPACT = 0xD5FA40B3;
    private const uint HOMING_HIT = 0x82040870, HOMING_FOLLOW = 0x25079C73;
    private const uint PAD_START = 0x03280C04, ROAD_START = 0x032806A0;
    private const int AIR_KILL = 2, BUTTON = 4, TRIPLE = 5, HOVER = 6, CEILING = 7;
    private const int THROW = 9, ZIP = 10, BOT = 12, DIG = 13, RAMP = 57, BOWLING = 59;
    private const int GRAVITY = 60, GLITCH = 61, BEACH = 62, CHEF = 63, MAYOR = 64;
    private const double MAX_STEP = 0.25, HOVER_SECONDS = 2, REST_SECONDS = 60, CANCEL_SECONDS = 1;
    private const float MIN_CLIMB = 0.5f, STILL = 0.2f, BEACH_RADIUS = 25, TALK_RADIUS = 4;
    private static readonly Vector3 KOKO_BEACH = new(1237.07f, 275.31f, 25.58f);
    private static readonly Vector3 WOODY = new(926.10f, 470.09f, 129.10f);
    private static readonly Vector3 FINK = new(1098.52f, 406.01f, 25.24f);
    private static readonly Vector3 FINK_GATE = new(1158.18f, 382.97f, 26.39f);
    private readonly Lock _gate = new();
    private readonly HashSet<int> _awarded = [];
    private Area _area;
    private double _hover, _rest, _cancel;
    private Vector3 _anchor;
    private Vector2? _hang;
    private uint _previous, _cancelled, _thrower, _projectile;
    private bool _dropped;
    internal volatile bool Focused;

    internal void Opened(string path)
    {
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        if (!path.Equals(TITLE, comparison) &&
            !(path.StartsWith(LEVELS, comparison) && path.EndsWith(STREAM, comparison))) return;

        lock (_gate)
        {
            _area = path switch
            {
                _ when path.Equals(EXCAVATION, comparison) => Area.Excavation,
                _ when path.Equals(VILLAGE, comparison) => Area.Village,
                _ when path.Equals(FACILITY, comparison) => Area.Facility,
                _ when path.StartsWith(STAGE, comparison) || path.StartsWith(HUB, comparison)
                    || path.StartsWith(ROAD, comparison) => Area.Story,
                _ => Area.Other
            };
            _ResetActions();
        }
    }

    internal void ResetAwards()
    {
        lock (_gate) _ResetActions();
    }

    private void _ResetActions()
    {
        _awarded.Clear();
        _rest = _hover = NONE;
        _thrower = _projectile = NONE;
        _ResetKnuckles();
    }

    private void _ResetKnuckles()
    {
        _cancelled = _previous = NONE;
        _cancel = NONE;
        _dropped = false;
        _hang = null;
    }

    internal void Cancelled(uint actor)
    {
        lock (_gate)
        {
            _cancelled = actor;
            _cancel = CANCEL_SECONDS;
            _previous = RISE;
        }
    }

    private void _Earn(int id)
    {
        if (!_awarded.Add(id)) return;

        earn(id);
    }

    private static bool _Valid(uint actor) =>
        actor >= Runtime.DEFAULT_HEAP_START && actor < Runtime.DEFAULT_HEAP_END - CUTSCENE &&
        M.IsMapped(actor, CUTSCENE + BYTE);

    private static bool _Human(uint actor) =>
        _Valid(actor) && StoryCoop.HumanHero(actor) && M.R8(actor + CUTSCENE) == NONE;

    private static uint _Actor(uint id, uint slot = NONE)
    {
        if (slot >= SLOTS || id == NONE) return NONE;

        uint actor = M.R32(ROSTER + slot * WORD);
        if (_Human(actor))
        {
            uint entity = M.R32(actor + ENTITY);
            if (entity != NONE && M.IsMapped(entity, ENTITY_ID + WORD) && M.R32(entity + ENTITY_ID) == id) return actor;
        }

        return _Actor(id, slot + 1);
    }

    private static Vector3 _Position(uint actor)
    {
        uint entity = M.R32(actor + ENTITY);
        return entity != NONE && M.IsMapped(entity, Z + WORD)
            ? new((float)M.RF32(entity + X), (float)M.RF32(entity + Y), (float)M.RF32(entity + Z)) : new(float.NaN);
    }

    private static uint _Move(uint actor, uint offset = NONE)
    {
        uint move = M.R32(actor + CURRENT_MOVE);
        return move != NONE && M.IsMapped(move, TAG + WORD) ? M.R32(move + offset) : NONE;
    }

    internal void Observe(Cpu cpu, uint pc)
    {
        lock (_gate)
        {
            if (_area == Area.Other || !M.IsMapped(ROSTER, SLOTS * WORD)) return;

            switch (pc)
            {
                case LyricHooks.UPDATE:
                    _Update(cpu.r3, cpu.f1);
                    break;
                case LyricHooks.LAUNCH when cpu.lr is PAD_START or ROAD_START && _Human(cpu.r3):
                    bounce();
                    break;
                case LyricHooks.SWITCH:
                    _Switch(cpu.r27);
                    break;
                case LyricHooks.ZIPWIRE:
                case LyricHooks.ZIPLINE:
                    if (_Human(cpu.r3)) _Earn(ZIP);
                    break;
                case LyricHooks.BUDDY when cpu.r3 != NONE:
                    _Earn(BOT);
                    break;
                case LyricHooks.RAMP when _area == Area.Facility && _Is(cpu.r4, Hero.Sonic):
                    _Earn(RAMP);
                    break;
                case LyricHooks.THROW when cpu.r5 != NONE && _Actor(cpu.r31) != NONE:
                    _thrower = cpu.r31;
                    _projectile = cpu.r5;
                    _Earn(THROW);
                    break;
                case LyricHooks.REACTION:
                    _Reaction(cpu.r3);
                    break;
                case LyricHooks.HIT when cpu.r30 != NONE && _Human(cpu.r28):
                    _Hit(cpu.r28);
                    break;
                case LyricHooks.HANG when _Is(cpu.r3, Hero.Knuckles):
                    _Hang(_Position(cpu.r3));
                    break;
                case LyricHooks.DROP when _Is(cpu.r3, Hero.Knuckles):
                    _hang = null;
                    _dropped = cpu.r4 is FALL or ATTACK;
                    break;
            }
        }
    }

    private static bool _Is(uint actor, Hero hero) => _Human(actor) && (Hero)M.R32(actor + TYPE) == hero;

    private void _Hang(Vector3 position)
    {
        var xy = new Vector2(position.X, position.Y);
        _hang ??= xy;
        if (!(Vector2.Distance(_hang.Value, xy) >= MIN_CLIMB)) return;

        _Earn(CEILING);
    }

    private void _Switch(uint damage)
    {
        if (damage == NONE || !M.IsMapped(damage, DAMAGE_TYPE + WORD) ||
            !HasAny(M.R32(damage + DAMAGE_TYPE), BUTT_STOMP)) return;

        if (_Actor(M.R32(damage + DAMAGE_OWNER)) == NONE) return;

        _Earn(BUTTON);
    }

    private void _Reaction(uint enemy)
    {
        if (_projectile == NONE || !M.IsMapped(enemy, DAMAGE_FLAGS + WORD) ||
            !HasAny(M.R32(enemy + DAMAGE_FLAGS), THROWN) || M.R32(enemy + SOURCE) != _thrower) return;

        uint entity = M.R32(enemy + ENTITY);
        if (entity == NONE || !M.IsMapped(entity, ENTITY_ID + WORD)) return;

        uint target = M.R32(entity + ENTITY_ID);
        if (target == NONE || target == _projectile) return;

        _Earn(BOWLING);
    }

    private static bool _IsAirAttack(uint move) =>
        move is TARGETED_HOMING or TARGETED_IMPACT or HOMING or AIR_DASH or HOMING_HIT or HOMING_FOLLOW;

    private void _Hit(uint actor)
    {
        uint move = _Move(actor);
        var hero = (Hero)M.R32(actor + TYPE);
        if (hero == Hero.Sonic && _IsAirAttack(move) && HasAny(M.R32(actor + FLAGS), KILL)) _Earn(AIR_KILL);
        if (hero != Hero.Knuckles || !_dropped || !(_Move(actor, TAG) == STOMP || move == STOMP_IMPACT)) return;

        _Earn(GRAVITY);
    }

    private void _Reset(Hero hero)
    {
        switch (hero)
        {
            case Hero.Sonic: _rest = NONE; break;
            case Hero.Tails: _hover = NONE; break;
            case Hero.Knuckles: _ResetKnuckles(); break;
        }
    }

    private void _Update(uint actor, double dt)
    {
        if (!_Valid(actor)) return;

        var hero = (Hero)M.R32(actor + TYPE);
        if (!_Human(actor))
        {
            _Reset(hero);
            return;
        }

        if (dt is not (> NONE and <= MAX_STEP) || !M.IsMapped(UI_BLOCK, BYTE) || M.R8(UI_BLOCK) != NONE) return;

        uint state = M.R32(actor + STATE);
        switch (hero)
        {
            case Hero.Amy:
                if (state == JUMP && M.R32(actor + THIRD_JUMP) != NONE) _Earn(TRIPLE);
                break;
            case Hero.Tails:
                _hover = state == GLIDE ? _hover + dt : NONE;
                if (_hover >= HOVER_SECONDS) _Earn(HOVER);
                break;
            case Hero.Sonic:
                _Sonic(actor, state, dt);
                break;
            case Hero.Knuckles:
                _Knuckles(actor, state, dt);
                break;
        }
    }

    private void _Sonic(uint actor, uint state, double dt)
    {
        if (_area == Area.Excavation && Vector3.Distance(_Position(actor), WOODY) <= TALK_RADIUS && chefComplete())
            _Earn(CHEF);
        if (_area != Area.Village || !Focused) return;

        Vector3 position = _Position(actor);
        if (state != IDLE || !(Vector3.Distance(position, KOKO_BEACH) <= BEACH_RADIUS))
        {
            _rest = NONE;
            return;
        }

        if (_rest == NONE || Vector3.Distance(position, _anchor) > STILL)
        {
            _rest = NONE;
            _anchor = position;
        }

        _rest += dt;
        if (_rest < REST_SECONDS) return;

        _Earn(BEACH);
    }

    private void _Knuckles(uint actor, uint state, double dt)
    {
        if (_area == Area.Village)
        {
            Vector3 position = _Position(actor);
            if ((Vector3.Distance(position, FINK) <= TALK_RADIUS || Vector3.Distance(position, FINK_GATE) <= TALK_RADIUS) &&
                townRepaired()) _Earn(MAYOR);
        }

        uint move = state == ATTACK ? _Move(actor) : NONE;
        if (move == UPPERCUT && _previous is BURROW or DIVE) _Earn(DIG);
        if (state != FALL && !(state == ATTACK && (_Move(actor, TAG) == STOMP || move == STOMP_IMPACT)))
            _dropped = false;
        if (_cancelled == actor) _CheckRise(state, move, dt);
        _previous = move;
    }

    private void _CheckRise(uint state, uint move, double dt)
    {
        _cancel -= dt;
        if (_cancel <= NONE || state is not (ATTACK or FALL or IDLE) || M.R8(_cancelled + GROUNDED) != NONE)
            _cancelled = NONE;
        else if (move == RISE && _previous != RISE)
        {
            _Earn(GLITCH);
            _cancelled = NONE;
        }
    }
}
