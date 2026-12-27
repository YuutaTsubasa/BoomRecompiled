using Boom.Formats.Wiiu;
using Boom.Wiiu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class SplitRouteTests
{
    private const string PLANT = "/content/sonic_crytek/levels/level06_oceanwaterfall.wiiu.stream";
    private const string OTHER = "/content/sonic_crytek/levels/level05_sunkenruins.wiiu.stream";
    private const uint PAGE = 0x10000, ROSTER = 0x114707A4, TABLE_PAGE = 0x11470000, WORD = 4;
    private const uint ACTOR = 0x12020000, STRIDE = 0x3000, ENTITY = 8, POSITION = 0x10918DD0, STEP = 0x2E0, ENTITY_PAGE = 0x10910000;
    private const uint SONIC = ACTOR, TAILS = ACTOR + STRIDE, AMY = ACTOR + 3 * STRIDE;
    private const uint STATE = 6984, HUMAN = 7184, LOCK = 7196, X = 40, Y = 44, Z = 48;
    private const uint RESPAWNING = 11, PULLING = 44, IDLE = 1, STOP = 1, FREE = 0, SLOTS = 4;
    private const byte PLAYER = 1, BOT = 0;
    private const float CENTER = 1118, LEVER = 608, FLOOR = 68, OUTSIDE = 685;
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

    internal static void WaterPlant()
    {
        M.Initialize();
        M.Map(TABLE_PAGE, PAGE);
        M.Map(ACTOR, PAGE);
        M.Map(ENTITY_PAGE, PAGE);
        var unsupported = new SplitRoute(SYMBOLS[..^1]);
        _Reset();
        unsupported.Opened(PLANT);
        unsupported.OnInput();
        _Respawn(unsupported, FREE);

        var fix = new SplitRoute(SYMBOLS);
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
