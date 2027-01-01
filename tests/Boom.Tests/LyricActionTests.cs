using Boom.Formats.Wiiu;
using Boom.Wiiu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class LyricActionTests
{
    private const string ROOT = "/content/sonic_crytek/levels/";
    private const string VILLAGE = ROOT + "hub02_seasidevillage.wiiu.stream";
    private const string DIG_SITE = ROOT + "hub01_excavationsite.wiiu.stream";
    private const string TEAM = ROOT + "bm_01_01.wiiu.stream";
    private const string RESEARCH = ROOT + "level02_ancientfactorypresent_a.wiiu.stream";
    private const string UPDATE_NAME = "StateUpdate__15CBrbAICompanionFf";
    private const uint PAGE = 0x10000, ROSTER_PAGE = 0x11470000, ROSTER = 0x114707A4;
    private const uint UI_PAGE = 0x10660000, PAUSE = 0x1066CBB0;
    private const uint ACTOR = 0x12100000, ENTITY = ACTOR + 0x3000, MOVE = ACTOR + 0x3100;
    private const uint ENEMY = ACTOR + 0x4000, ROBOT = ACTOR + 0x7000, DAMAGE = ACTOR + 0x8000;
    private const uint HUMAN = ACTOR + 0x1C10, TYPE = ACTOR + 0x2074, STATE = ACTOR + 0x1B48;
    private const uint MOVE_PTR = ACTOR + 0x17EC, TAG = MOVE + 0x18, JUMPS = ACTOR + 0x153C;
    private const uint SCENE = ACTOR + 0x20CE, FLAGS = ACTOR + 0x1A34, HIT_FLAGS = ENEMY + 0x1A78;
    private const uint TRACKING = 0x4CF31109, IMPACT = 0xD5FA40B3, DROP = 0xC1CFDABB, LIGHT_FINISH = 0x08F72DE8;
    private const uint NONLETHAL = 0x2000;
    private const uint GROUNDED = ACTOR + 0x1534;
    private const uint OWNER = ENEMY + 0x1A5C, POINTER = 8, SOURCE = 0xC, HERO_ID = 126, ENEMY_ID = 214;
    private const uint PROJECTILE = 182, KILL = 0x4000, TOSSED = 0x10000;
    private const uint DAMAGE_TYPE = DAMAGE + 0x14, STOMP_DAMAGE = 8;
    private const uint SONIC = 0, TAILS = 1, KNUCKLES = 2, AMY = 3, STOMP = 4;
    private const uint IDLE = 1, JUMP = 4, GLIDE = 5, FALL = 6, ATTACK = 7;
    private const uint PAD = 0x03280C04, REPEAT = 0x03281FB0, DASH = 0x9FEE5DCB;
    private const uint RISE = 0x9970D617, BURROW = 0x0AA688D1, UPPERCUT = 0xD2416870;
    private const int FIRST = 0, ONCE = 1, SECOND = 4, MINUTE = SECOND * 60;
    private const byte OFF = 0, ON = 1;
    private const double STEP = 0.25;
    private const int AIR_KILL = 2, SWITCH = 4, TRIPLE = 5, HOVER = 6, CLIMB = 7, THROW = 9, DIG = 13;
    private const int RAMP = 57, BOWL = 59, GRAVITY = 60, GLITCH = 61, BEACH = 62, CHEF = 63, MAYOR = 64;

    private static void _Place(double x, double y, double z)
    {
        const uint xPos = ENTITY + 0x5C, yPos = ENTITY + 0x6C, zPos = ENTITY + 0x7C;
        M.WF32D(xPos, x);
        M.WF32D(yPos, y);
        M.WF32D(zPos, z);
    }

    private static Cpu _Prepare()
    {
        M.Initialize();
        M.Map(ROSTER_PAGE, PAGE);
        M.Map(ACTOR, PAGE);
        M.Map(UI_PAGE, PAGE);
        M.W32(ROSTER, ACTOR);
        M.W32(ACTOR + POINTER, ENTITY);
        M.W32(ENTITY + POINTER, HERO_ID);
        M.W32(MOVE_PTR, MOVE);
        M.W32(MOVE, OFF);
        M.W32(TAG, OFF);
        M.W8(HUMAN, ON);
        M.W8(SCENE, OFF);
        M.W8(GROUNDED, OFF);
        M.W8(PAUSE, OFF);
        M.W32(TYPE, SONIC);
        M.W32(STATE, IDLE);
        _Place(OFF, OFF, OFF);
        return new() { r3 = ACTOR, r4 = ACTOR, r28 = ACTOR, f1 = STEP };
    }

    internal static void Gameplay()
    {
        const uint size = 6028;
        Equal(LyricHooks.UPDATE, LyricHooks.Find(LyricHooks.UPDATE, size, UPDATE_NAME));
        Equal(LyricHooks.OFF, LyricHooks.Find(LyricHooks.UPDATE, size + ON, UPDATE_NAME));
        Equal(false, LyricHooks.Supported([new(UPDATE_NAME, LyricHooks.UPDATE, size, OFF, FIRST)]));
        var awards = new List<int>();
        int bounces = FIRST;
        var actions = new LyricActions(awards.Add, () => bounces++, () => false, () => false);
        Cpu cpu = _Prepare();
        void Observe(uint pc) => actions.Observe(cpu, pc);
        cpu.lr = PAD;
        actions.Opened(TEAM);
        Observe(LyricHooks.LAUNCH);
        actions.Opened(VILLAGE);
        M.W8(HUMAN, OFF);
        Observe(LyricHooks.LAUNCH);
        M.W8(HUMAN, ON);
        Observe(LyricHooks.LAUNCH);
        cpu.lr = REPEAT;
        Observe(LyricHooks.LAUNCH);
        Equal(ONCE, bounces);
        Observe(LyricHooks.RAMP);
        Equal(false, awards.Any());
        actions.Opened(RESEARCH);
        Observe(LyricHooks.RAMP);
        M.W32(TYPE, AMY);
        M.W32(STATE, JUMP);
        M.W32(JUMPS, ON);
        Observe(LyricHooks.UPDATE);
        Equal(true, awards is [RAMP, TRIPLE]);
        awards.Clear();

        M.W32(TYPE, KNUCKLES);
        M.W32(STATE, ATTACK);
        M.W32(MOVE, BURROW);
        Observe(LyricHooks.UPDATE);
        M.W32(MOVE, UPPERCUT);
        Observe(LyricHooks.UPDATE);
        M.W32(MOVE, RISE);
        actions.Cancelled(ACTOR);
        Observe(LyricHooks.UPDATE);
        M.W32(STATE, IDLE);
        M.W8(GROUNDED, ON);
        Observe(LyricHooks.UPDATE);
        M.W8(GROUNDED, OFF);
        M.W32(STATE, ATTACK);
        Observe(LyricHooks.UPDATE);
        Equal(true, awards is [DIG]);
        actions.Cancelled(ACTOR);
        M.W32(STATE, FALL);
        Observe(LyricHooks.UPDATE);
        M.W32(STATE, ATTACK);
        Observe(LyricHooks.UPDATE);
        Observe(LyricHooks.HANG);
        _Place(ON, OFF, OFF);
        Observe(LyricHooks.HANG);
        cpu.r4 = FALL;
        Observe(LyricHooks.DROP);
        M.W32(TAG, STOMP);
        cpu.r27 = DAMAGE;
        M.W32(DAMAGE + SOURCE, HERO_ID);
        M.W32(DAMAGE_TYPE, OFF);
        Observe(LyricHooks.SWITCH);
        Equal(CLIMB, awards.Last());
        M.W32(DAMAGE_TYPE, STOMP_DAMAGE);
        Observe(LyricHooks.SWITCH);
        Observe(LyricHooks.HIT);
        Equal(true, awards is [DIG, GLITCH, CLIMB, SWITCH]);
        cpu.r30 = ENEMY;
        Observe(LyricHooks.HIT);
        Equal(GRAVITY, awards.Last());
        awards.Clear();

        M.W32(TYPE, SONIC);
        M.W32(TAG, OFF);
        M.W32(MOVE, DASH);
        M.W32(FLAGS, OFF);
        Observe(LyricHooks.HIT);
        Equal(false, awards.Any());
        M.W32(FLAGS, KILL);
        Observe(LyricHooks.HIT);
        cpu.r31 = HERO_ID;
        cpu.r5 = PROJECTILE;
        Observe(LyricHooks.THROW);
        cpu.r3 = ENEMY;
        M.W32(ENEMY + POINTER, ROBOT);
        M.W32(ROBOT + POINTER, PROJECTILE);
        M.W32(OWNER, HERO_ID);
        M.W32(HIT_FLAGS, TOSSED);
        Observe(LyricHooks.REACTION);
        Equal(true, awards is [AIR_KILL, THROW]);
        M.W32(ROBOT + POINTER, ENEMY_ID);
        Observe(LyricHooks.REACTION);
        Equal(BOWL, awards.Last());
        M.W32(ROSTER, OFF);
    }

    internal static void TargetedHoming()
    {
        var awards = new List<int>();
        var actions = new LyricActions(awards.Add, () => { }, () => false, () => false);
        var cpu = _Prepare();
        actions.Opened(DIG_SITE);
        M.W32(STATE, ATTACK);

        void Hit(uint move, uint flags)
        {
            M.W32(MOVE, move);
            M.W32(FLAGS, flags);
            actions.Observe(cpu, LyricHooks.HIT);
        }

        Hit(IMPACT, KILL);
        cpu.r30 = ENEMY;
        Hit(LIGHT_FINISH, KILL);
        Hit(DROP, KILL);
        M.W32(TYPE, TAILS);
        Hit(TRACKING, KILL);
        M.W32(TYPE, SONIC);
        Hit(TRACKING, NONLETHAL);
        Hit(IMPACT, NONLETHAL);
        Equal(false, awards.Any());

        Hit(IMPACT, KILL);
        Hit(IMPACT, KILL);
        Equal(true, awards is [AIR_KILL]);
        actions.ResetAwards();
        awards.Clear();
        Hit(TRACKING, KILL);
        Equal(true, awards is [AIR_KILL]);
        M.W32(ROSTER, OFF);
    }

    internal static void Timing()
    {
        const double beachX = 1237, beachY = 275, beachZ = 25;
        const double chefX = 926, chefY = 470, chefZ = 129;
        const double mayorX = 1099, mayorY = 406, mayorZ = 25;
        var awards = new List<int>();
        bool complete = false;
        var actions = new LyricActions(awards.Add, () => { }, () => complete, () => complete);
        Cpu cpu = _Prepare();
        void Tick(int steps) => Enumerable.Range(FIRST, steps).ToList().ForEach(_ => actions.Observe(cpu, LyricHooks.UPDATE));
        actions.Opened(VILLAGE);
        M.W32(TYPE, TAILS);
        M.W32(STATE, GLIDE);
        Tick(SECOND);
        M.W32(STATE, FALL);
        Tick(ONCE);
        M.W32(STATE, GLIDE);
        Tick(SECOND);
        Equal(false, awards.Any());
        Tick(SECOND);
        Equal(HOVER, awards.Single());
        M.W32(TYPE, SONIC);
        M.W32(STATE, IDLE);
        _Place(beachX, beachY, beachZ);
        Tick(MINUTE);
        actions.Focused = true;
        M.W8(PAUSE, ON);
        Tick(MINUTE);
        M.W8(PAUSE, OFF);
        M.W8(SCENE, ON);
        Tick(MINUTE);
        M.W8(SCENE, OFF);
        Tick(MINUTE - ONCE);
        Equal(HOVER, awards.Single());
        Tick(ONCE);
        Equal(BEACH, awards.Last());
        awards.Clear();
        actions.Opened(DIG_SITE);
        _Place(chefX, chefY, chefZ);
        Tick(ONCE);
        Equal(false, awards.Any());
        complete = true;
        Tick(ONCE);
        actions.Opened(VILLAGE);
        _Place(mayorX, mayorY, mayorZ);
        Tick(ONCE);
        Equal(CHEF, awards.Single());
        M.W32(TYPE, KNUCKLES);
        Tick(ONCE);
        Equal(MAYOR, awards.Last());
        M.W32(ROSTER, OFF);
    }
}
