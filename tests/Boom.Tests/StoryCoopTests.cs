using Boom.Formats.Wiiu;
using Boom.Wiiu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class StoryCoopTests
{
    private const string LEVELS = "/content/sonic_crytek/levels/";
    private const string STAGE = LEVELS + "level07_mysteryisland.wiiu.stream";
    private const string HUB = LEVELS + "hub02b_craterlake.wiiu.stream";
    private const string TEAM = LEVELS + "bm_01_01.wiiu.stream";
    private const string TITLE = "/content/sonic_crytek/movies/ui/start_press_a_view_bg.bk2";
    private const uint PAGE = 0x10000, TABLE_PAGE = 0x11470000, ROSTER = 0x114707A4, WORD = 4;
    private const uint ACTOR = 0x12020000, STRIDE = 0x3000, HUMAN = 7184, SLOTS = 4;
    private const uint PARTNER = ACTOR + STRIDE, SLOT = ROSTER + WORD;
    private const int POLLS = 12, FIRST = 0;
    private const uint MISSING = 0;
    private const byte PLAYER = 1, BOT = 0;
    private static readonly RplSymbol[] SYMBOLS =
    [
        new("GetHumanCount__15CBrbAICompanionSFv", 0x031F57B0, 76, 0, 0),
        new("IsPlayerControlled__15CBrbAICompanionCFv", 0x031F57A8, 8, 0, 0)
    ];

    private static void _Check(StoryCoop coop, bool expected)
    {
        Enumerable.Range(FIRST, POLLS).ToList().ForEach(_ => coop.OnInput());
        Equal(expected, coop.Active);
    }

    internal static void StoryPlayers()
    {
        M.Initialize();
        M.Map(TABLE_PAGE, PAGE);
        M.Map(ACTOR, PAGE);
        Enumerable.Range(FIRST, (int)SLOTS).ToList().ForEach(slot =>
        {
            var i = (uint)slot;
            var actor = ACTOR + i * STRIDE;
            M.W32(ROSTER + WORD * i, actor);
            M.W8(actor + HUMAN, actor == ACTOR ? PLAYER : BOT);
        });

        var coop = new StoryCoop(SYMBOLS);
        coop.Opened(STAGE);
        _Check(coop, false);
        M.W8(PARTNER + HUMAN, PLAYER);
        coop.OnInput();
        Equal(false, coop.Active);
        _Check(coop, true);

        coop.Opened(HUB);
        M.W32(SLOT, MISSING);
        _Check(coop, true);
        M.W32(SLOT, uint.MaxValue);
        _Check(coop, true);
        M.W32(SLOT, PARTNER);
        M.W8(PARTNER + HUMAN, BOT);
        coop.OnInput();
        Equal(true, coop.Active);
        _Check(coop, false);

        M.W8(PARTNER + HUMAN, PLAYER);
        _Check(coop, true);
        coop.Opened(TEAM);
        _Check(coop, false);
        coop.Opened(STAGE);
        _Check(coop, true);
        coop.Opened(TITLE);
        _Check(coop, false);

        var unsupported = new StoryCoop(SYMBOLS[..^1]);
        unsupported.Opened(STAGE);
        _Check(unsupported, false);
    }
}
