using Boom.Formats.Wiiu;
using Boom.Wiiu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class SplitRouteTests
{
    private const string PLANT = "/content/sonic_crytek/levels/level06_oceanwaterfall.wiiu.stream";
    private const string PIT = "/content/sonic_crytek/levels/level04_lyricsdigsite.wiiu.stream";
    private const string TOMB = "/content/sonic_crytek/levels/level01_lyricstomb.wiiu.stream";
    private const uint KNUCKLES = ACTOR + 2 * STRIDE, PIT_SONIC = 0x1094B440, PIT_KNUCKLES = PIT_SONIC + 2 * STEP;
    private const uint PIT_PAGE = 0x10940000, DYING = 10;
    private const float BRIDGE_X = 411.1f, BRIDGE_Y = 891, BRIDGE_Z = 247.4f, PLATFORM_Z = 272;
    private const string OTHER = "/content/sonic_crytek/levels/level05_sunkenruins.wiiu.stream";
    private const uint PAGE = 0x10000, ROSTER = 0x114707A4, TABLE_PAGE = 0x11470000, WORD = 4;
    private const uint ACTOR = 0x12020000, STRIDE = 0x3000, ENTITY = 8, POSITION = 0x10918DD0, STEP = 0x2E0, ENTITY_PAGE = 0x10910000;
    private const uint SONIC = ACTOR, TAILS = ACTOR + STRIDE, AMY = ACTOR + 3 * STRIDE;
    private const uint STATE = 6984, HUMAN = 7184, LOCK = 7196, X = 40, Y = 44, Z = 48;
    private const uint RESPAWNING = 11, PULLING = 44, IDLE = 1, STOP = 1, FREE = 0, SLOTS = 4;
    private const byte PLAYER = 1, BOT = 0;
    private const float CENTER = 1118, LEVER = 608, FLOOR = 68, OUTSIDE = 685;
    private const uint TRAVEL_SONIC = ENTITY_PAGE + STEP, TRAVEL_PARTNER = PIT_PAGE + STEP;
    private const uint UNMAPPED_PAGE = 0x108C0000;
    private static readonly RplSymbol[] SYMBOLS =
    [
        new("GetHumanCount__15CBrbAICompanionSFv", 0x031F57B0, 76, 0, 0),
        new("Cleanup_FollowCount__15CBrbAICompanionFv", 0x031F6E60, 12, 0, 0),
        new("StateEnter_Death__15CBrbAICompanionF17BRBCharacterState", 0x03285C94, 936, 0, 0)
    ];

    private static void _Reset()
    {
        Enumerable.Range((int)FREE, (int)SLOTS).ToList().ForEach(slot =>
        {
            var i = (uint)slot;
            var actor = ACTOR + i * STRIDE;
            M.W32(ROSTER + i * WORD, actor);
            M.W32(actor + ENTITY, POSITION + i * STEP);
            M.WF32(POSITION + i * STEP + X, CENTER);
            M.WF32(POSITION + i * STEP + Y, LEVER);
            M.WF32(POSITION + i * STEP + Z, FLOOR);
            M.W8(actor + HUMAN, actor == SONIC ? PLAYER : BOT);
            M.W32(actor + STATE, PULLING);
            M.W32(actor + LOCK, STOP);
        });
    }

    private static void _Respawn(SplitRoute fix, uint expected)
    {
        M.W32(AMY + STATE, RESPAWNING);
        M.W32(AMY + LOCK, FREE);
        fix.OnInput();
        Equal(expected, M.R32(AMY + LOCK));
    }

    private static void _RejectOtherStates(SplitRoute fix)
    {
        _Reset();
        fix.Opened(PLANT);
        M.W32(AMY + STATE, IDLE);
        fix.OnInput();
        _Respawn(fix, FREE);

        _Reset();
        M.W32(AMY + ENTITY, POSITION);
        fix.OnInput();
        _Respawn(fix, FREE);

        _Reset();
        fix.OnInput();
        M.W32(AMY + LOCK, FREE);
        fix.OnInput();
        Equal(FREE, M.R32(AMY + LOCK));
        fix.Opened(PLANT);
        _Respawn(fix, FREE);

        _Reset();
        fix.OnInput();
        M.W32(ROSTER, uint.MaxValue);
        _Respawn(fix, FREE);
    }

    private static void _Relocate(uint actor, uint entity, float x, float y, float z)
    {
        M.W32(actor + ENTITY, entity);
        M.WF32(entity + X, x);
        M.WF32(entity + Y, y);
        M.WF32(entity + Z, z);
    }

    private static void _TravelToPlant(SplitRoute fix)
    {
        _Reset();
        _Relocate(SONIC, TRAVEL_SONIC, CENTER, LEVER, FLOOR);
        _Relocate(AMY, TRAVEL_PARTNER, CENTER, LEVER, FLOOR);
        fix.Opened(PLANT);
    }

    private static void _CheckTravel(SplitRoute fix)
    {
        _TravelToPlant(fix);
        fix.OnInput();
        _Fall(fix, AMY, STOP);
        _Fall(fix, SONIC, STOP);

        M.W32(AMY + ENTITY, POSITION);
        _Respawn(fix, FREE);

        _TravelToPlant(fix);
        M.W32(AMY + ENTITY, UNMAPPED_PAGE);
        fix.OnInput();
        _Respawn(fix, FREE);

        _TravelToPlant(fix);
        M.W32(AMY + ENTITY, uint.MaxValue);
        fix.OnInput();
        _Respawn(fix, FREE);
    }

    private static void _EnterPit(SplitRoute fix, float height = BRIDGE_Z, uint sonic = PIT_SONIC, uint knuckles = PIT_KNUCKLES)
    {
        _Reset();
        _Relocate(SONIC, sonic, BRIDGE_X, BRIDGE_Y, height);
        _Relocate(KNUCKLES, knuckles, BRIDGE_X, BRIDGE_Y, PLATFORM_Z);
        M.W32(SONIC + STATE, IDLE);
        M.W32(KNUCKLES + STATE, IDLE);
        fix.Opened(PIT);
        fix.OnInput();
        M.WF32(sonic + Z, PLATFORM_Z);
    }

    private static void _Fall(SplitRoute fix, uint actor, uint expected)
    {
        M.W32(actor + LOCK, FREE);
        M.W32(actor + STATE, DYING);
        fix.OnInput();
        Equal(FREE, M.R32(actor + LOCK));
        M.W32(actor + STATE, RESPAWNING);
        fix.OnInput();
        Equal(expected, M.R32(actor + LOCK));
        M.W32(actor + STATE, IDLE);
        fix.OnInput();
    }

    internal static void PitRespawn()
    {
        M.Initialize();
        M.Map(TABLE_PAGE, PAGE);
        M.Map(ACTOR, PAGE);
        M.Map(ENTITY_PAGE, PAGE);
        M.Map(PIT_PAGE, PAGE);
        var fix = new SplitRoute(SYMBOLS);
        _EnterPit(fix);
        M.W8(SONIC + HUMAN, BOT);
        M.W8(KNUCKLES + HUMAN, PLAYER);
        _Fall(fix, KNUCKLES, STOP);
        M.W8(KNUCKLES + HUMAN, BOT);
        M.W8(SONIC + HUMAN, PLAYER);
        _Fall(fix, SONIC, STOP);
        _Fall(fix, KNUCKLES, STOP);

        _FallAfterReunion(fix);

        _EnterPit(fix, sonic: TRAVEL_SONIC, knuckles: TRAVEL_PARTNER);
        _Fall(fix, KNUCKLES, STOP);
        _FallAfterReunion(fix);

        _EnterPit(fix, PLATFORM_Z);
        _Fall(fix, SONIC, FREE);
        _EnterPit(fix);
        M.W32(KNUCKLES + LOCK, FREE);
        M.W32(KNUCKLES + STATE, RESPAWNING);
        fix.OnInput();
        Equal(FREE, M.R32(KNUCKLES + LOCK));
        _EnterPit(fix);
        M.W8(KNUCKLES + HUMAN, PLAYER);
        _Fall(fix, SONIC, FREE);
        _EnterPit(fix);
        M.W32(AMY + LOCK, FREE);
        _Fall(fix, SONIC, FREE);
        _EnterPit(fix);
        fix.Opened(PIT);
        _Fall(fix, SONIC, FREE);
    }

    private static void _FallAfterReunion(SplitRoute fix)
    {
        M.W32(SONIC + LOCK, FREE);
        M.W32(KNUCKLES + LOCK, FREE);
        fix.OnInput();
        Equal(FREE, M.R32(SONIC + LOCK));
        _Fall(fix, KNUCKLES, FREE);
    }

    internal static void TombTube()
    {
        const float approach = 1111.2f, lane = 799.84f, floor = 74.8f, pad = 1114.43f, bounce = 78.17f;
        const float start = 1108.17f, transport = 81.08f;
        M.Initialize();
        M.Map(TABLE_PAGE, PAGE);
        M.Map(ACTOR, PAGE);
        M.Map(ENTITY_PAGE, PAGE);
        _Reset();
        _Relocate(SONIC, POSITION, approach, lane, floor);
        var unsupported = new SplitRoute(SYMBOLS[..^1]);
        unsupported.Opened(TOMB);
        Equal(false, unsupported.AtTombTube());
        var fix = new SplitRoute(SYMBOLS);
        Equal(false, fix.AtTombTube());
        fix.Opened(TOMB.ToUpperInvariant());
        Equal(true, fix.AtTombTube());
        _Relocate(SONIC, POSITION, pad, lane, bounce);
        Equal(true, fix.AtTombTube());
        _Relocate(SONIC, POSITION, pad, lane, transport);
        Equal(false, fix.AtTombTube());
        _Relocate(SONIC, POSITION, start, lane, floor);
        Equal(false, fix.AtTombTube());
        _Relocate(SONIC, POSITION, pad, OUTSIDE, floor);
        Equal(false, fix.AtTombTube());
        _Relocate(SONIC, POSITION, pad, lane, floor);
        M.W8(SONIC + HUMAN, BOT);
        Equal(false, fix.AtTombTube());
        M.W8(SONIC + HUMAN, PLAYER);
        M.W32(SONIC + LOCK, FREE);
        Equal(false, fix.AtTombTube());
        M.W32(SONIC + LOCK, STOP);
        fix.Opened(OTHER);
        Equal(false, fix.AtTombTube());
        fix.Opened(TOMB);
        M.W32(SONIC + ENTITY, UNMAPPED_PAGE);
        Equal(false, fix.AtTombTube());
        M.W32(ROSTER, uint.MaxValue);
        Equal(false, fix.AtTombTube());
    }

    internal static void WaterPlant()
    {
        M.Initialize();
        M.Map(TABLE_PAGE, PAGE);
        M.Map(ACTOR, PAGE);
        M.Map(ENTITY_PAGE, PAGE);
        M.Map(PIT_PAGE, PAGE);
        var unsupported = new SplitRoute(SYMBOLS[..^1]);
        _Reset();
        unsupported.Opened(PLANT);
        unsupported.OnInput();
        _Respawn(unsupported, FREE);

        var fix = new SplitRoute(SYMBOLS);
        _CheckTravel(fix);
        _RejectOtherStates(fix);
        _Reset();
        fix.Opened(PLANT);
        M.WF32(POSITION + Y, OUTSIDE);
        fix.OnInput();
        _Respawn(fix, FREE);

        _Reset();
        fix.OnInput();
        M.W8(SONIC + HUMAN, BOT);
        M.W8(AMY + HUMAN, PLAYER);
        _Respawn(fix, STOP);
        M.W32(TAILS + LOCK, FREE);
        _Respawn(fix, FREE);

        _Reset();
        fix.OnInput();
        M.W8(AMY + HUMAN, PLAYER);
        _Respawn(fix, FREE);
        _Reset();
        fix.OnInput();
        fix.Opened(OTHER);
        _Respawn(fix, FREE);
    }
}
