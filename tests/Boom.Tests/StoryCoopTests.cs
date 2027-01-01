using Boom.Formats.Wiiu;
using Boom.Launcher;
using Boom.Wiiu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class StoryCoopTests
{
    private const string LEVELS = "/content/sonic_crytek/levels/";
    private const string STAGE = LEVELS + "level07_mysteryisland.wiiu.stream";
    private const string EXCAVATION = LEVELS + "hub01_excavationsite.wiiu.stream";
    private const string HUB = LEVELS + "hub02b_craterlake.wiiu.stream";
    private const string TEAM = LEVELS + "bm_01_01.wiiu.stream";
    private const string TITLE = "/content/sonic_crytek/movies/ui/start_press_a_view_bg.bk2";
    private const uint PAGE = 0x10000, TABLE_PAGE = 0x11470000, ROSTER = 0x114707A4, WORD = 4;
    private const uint ACTOR = 0x12020000, STRIDE = 0x3000, HUMAN = 7184, SLOTS = 4;
    private const uint PARTNER = ACTOR + STRIDE, SLOT = ROSTER + WORD;
    private const int POLLS = 12, FIRST = 0;
    private const string BLOCKED = "blocked";
    private const uint MISSING = 0;
    private const byte PLAYER = 1, BOT = 0;
    private static readonly RplSymbol[] SYMBOLS =
    [
        new("GetHumanCount__15CBrbAICompanionSFv", 0x031F57B0, 76, 0, 0),
        new("IsPlayerControlled__15CBrbAICompanionCFv", 0x031F57A8, 8, 0, 0)
    ];

    internal static void FirstLevelProfile()
    {
        var opened = new List<string>();
        new StoryCoop([], opened.Add).Opened(HUB);
        var coop = new StoryCoop(SYMBOLS, opened.Add);
        coop.Opened(TITLE);
        coop.Opened(TEAM);
        coop.Opened(EXCAVATION);
        coop.Opened(EXCAVATION);
        coop.Opened(STAGE);
        Equal(EXCAVATION, opened.Single());
        Equal(false, coop.Excavating);
        Equal(true, coop.SoloScene);

        opened.Clear();
        new StoryCoop(SYMBOLS, opened.Add).Opened(STAGE);
        Equal(STAGE, opened.Single());
    }

    internal static void LevelProfileStorage()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var roots = new List<string>();
            var profiles = new List<string>();
            void Start(string path) => LevelProfile.TryStart(directory.FullName, path, roots.Add, profiles.Add);
            Start(HUB);
            Start(HUB.ToUpperInvariant());
            Start(STAGE);
            Equal(directory.FullName, roots.Distinct().Single());
            Equal(true, profiles.All(name => name == Path.GetFileName(name)));
            Equal(true, profiles is [var hub, var sameHub, var stage] && hub == sameHub && hub != stage);

            profiles.Clear();
            var blocked = Path.Combine(directory.FullName, BLOCKED);
            File.WriteAllBytes(blocked, []);
            try
            {
                LevelProfile.TryStart(blocked, HUB, roots.Add, profiles.Add);
                Equal(false, profiles.Any());
                LevelProfile.TryStart(directory.FullName, HUB, roots.Add, _ => Directory.CreateDirectory(blocked));
            }
            finally { File.Delete(blocked); }
        }
        finally { directory.Delete(); }
    }

    private static void _Check(StoryCoop coop, bool expected)
    {
        Enumerable.Range(FIRST, POLLS).ToList().ForEach(_ => coop.OnInput());
        Equal(expected, coop.Active);
    }

    private static readonly RplSymbol[] MOVEMENT =
    [
        .. SYMBOLS,
        new("StateUpdate__15CBrbAICompanionFf", 0x032135C8, 6028, 0, 0),
        new("UpdateMovement__15CBrbAICompanionFv", 0x03209E60, 4812, 0, 0),
        new("AddMovement__18CAnimatedCharacterFRC21SCharacterMoveRequest", 0x0284C9A8, 236, 0, 0)
    ];

    internal static void KnucklesAttack()
    {
        const uint knuckles = SLOT + WORD, caller = 0x0306EBA4, state = ACTOR + 0x1B48, attack = 7;
        const uint move = ACTOR + 0x17EC, rising = 0x9970D617, stomp = 0xC1CFDABB;
        var story = new StoryCoop(SYMBOLS);
        bool Keep() => story.KeepKnucklesAttack(ACTOR, caller);

        M.Initialize();
        M.Map(TABLE_PAGE, PAGE);
        M.Map(ACTOR, PAGE);
        M.W32(knuckles, ACTOR);
        M.W8(ACTOR + HUMAN, PLAYER);
        M.W32(state, attack);
        M.W32(move, PARTNER);
        M.W32(PARTNER, rising);
        Equal(true, Keep());
        Equal(false, new StoryCoop([]).KeepKnucklesAttack(ACTOR, caller));
        Equal(false, story.KeepKnucklesAttack(ACTOR, caller + WORD));
        M.W32(PARTNER, stomp);
        Equal(false, Keep());
        M.W32(PARTNER, rising);
        M.W8(ACTOR + HUMAN, BOT);
        Equal(false, Keep());
        M.W8(ACTOR + HUMAN, PLAYER);
        M.W32(knuckles, PARTNER);
        Equal(false, Keep());
        M.W32(knuckles, ACTOR);
        M.W32(move, uint.MaxValue);
        Equal(false, Keep());
    }

    internal static void HubMovement()
    {
        var original = LiveOptions.Current;
        try { _HubMovement(); }
        finally { LiveOptions.Current = original; }
    }

    private static void _HubMovement()
    {
        const uint apply = 0x0284C9A8, submit = 0x0320AD04;
        const uint stack = ACTOR + STRIDE * 3, request = stack + 0x108;
        const uint x = request + 4, y = request + 8, z = request + 12;
        const uint run = 2, sprint = 3, airborne = 6, chase = 68, state = ACTOR + 0x1B48, speed = ACTOR + 0x161C;
        const float vx = 3, vy = -4, vz = 2, fasterX = 3.75f, fasterY = -5, normal = 7.5f;
        Equal(null, HubRun.Create(MOVEMENT[..^1]));
        var hook = HubRun.Create(MOVEMENT)!;
        Equal(submit, hook.ReturnAddress);
        var story = new StoryCoop(MOVEMENT);
        M.Initialize();
        M.Map(TABLE_PAGE, PAGE);
        M.Map(ACTOR, PAGE);
        M.W32(ROSTER, ACTOR);
        M.W8(ACTOR + HUMAN, PLAYER);
        M.W32(state, run);
        M.WF32(speed, normal);
        var cpu = new Cpu { r30 = ACTOR, r1 = stack, r4 = request, lr = submit };

        void CheckMove(bool active)
        {
            M.WF32(x, vx);
            M.WF32(y, vy);
            M.WF32(z, vz);
            hook.Adjust(cpu, apply, story);
            Equal((double)(active ? fasterX : vx), M.RF32(x));
            Equal((double)(active ? fasterY : vy), M.RF32(y));
            Equal((double)vz, M.RF32(z));
            Equal((double)normal, M.RF32(speed));
        }

        LiveOptions.Current = LiveOptions.Current with { FasterHub = RunSpeed.X125, FasterStage = RunSpeed.Off };
        CheckMove(false);
        story.Opened(EXCAVATION);
        Equal(true, story.Excavating);
        Equal(RunSpeed.X125, story.Speed);
        story.Opened(HUB);
        Equal(false, story.Excavating);
        CheckMove(true);
        LiveOptions.Current = LiveOptions.Current with { FasterHub = RunSpeed.Off };
        CheckMove(false);
        LiveOptions.Current = LiveOptions.Current with { FasterHub = RunSpeed.X125 };
        CheckMove(true);
        M.W8(ACTOR + HUMAN, BOT);
        CheckMove(false);
        M.W8(ACTOR + HUMAN, PLAYER);
        M.W32(state, sprint);
        CheckMove(true);
        const float nearLimit = 8, limit = 9.375f, launch = 12, stationary = 0;
        M.WF32(x, nearLimit);
        M.WF32(y, stationary);
        hook.Adjust(cpu, apply, story);
        Equal((double)limit, M.RF32(x));
        M.WF32(x, launch);
        hook.Adjust(cpu, apply, story);
        Equal((double)launch, M.RF32(x));
        M.W32(state, chase);
        CheckMove(false);
        M.W32(state, airborne);
        CheckMove(false);
        M.W32(state, run);
        cpu.lr = MISSING;
        CheckMove(false);
        cpu.lr = submit;
        story.Opened(STAGE);
        CheckMove(false);
        LiveOptions.Current = LiveOptions.Current with { FasterStage = RunSpeed.X200 };
        const double twice = 2;
        hook.Adjust(cpu, apply, story);
        Equal(vx * twice, M.RF32(x));
        Equal(vy * twice, M.RF32(y));
        Equal((double)vz, M.RF32(z));
        M.W32(state, chase);
        CheckMove(false);
        M.W32(state, run);
        story.Opened(TEAM);
        CheckMove(false);
        story.Opened(HUB);
        CheckMove(true);
        story.Opened(TITLE);
        CheckMove(false);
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
        var reader = coop.Opened(STAGE)!;
        _Check(coop, false);
        Equal(true, coop.SoloScene);
        Equal(true, coop.Icon == WindowIcon.LAUNCHER);
        LyricPortraitTests.Load(reader);
        coop.OnInput();
        Equal(LyricPortraitTests.SONIC, LyricPortraitTests.Center(coop.Icon));
        M.W8(ACTOR + HUMAN, BOT);
        coop.OnInput();
        Equal(true, coop.Icon == WindowIcon.LAUNCHER);
        M.W8(PARTNER + HUMAN, PLAYER);
        coop.OnInput();
        Equal(LyricPortraitTests.TAILS, LyricPortraitTests.Center(coop.Icon));
        const uint managerPage = 0x10680000, manager = 0x106814B4, input = 0x1AD4, first = 12;
        M.Map(managerPage, PAGE);
        M.W32(manager, managerPage);
        M.W32(managerPage + first, PARTNER);
        M.W32(PARTNER + input, PARTNER);
        M.W8(ACTOR + HUMAN, PLAYER);
        coop.OnInput();
        Equal(LyricPortraitTests.TAILS, LyricPortraitTests.Center(coop.Icon));
        Equal(false, coop.Active);
        _Check(coop, true);
        Equal(false, coop.SoloScene);

        Equal(true, coop.Opened(HUB) == null);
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
        Equal(true, coop.Icon == WindowIcon.LAUNCHER);

        var unsupported = new StoryCoop(SYMBOLS[..^1]);
        unsupported.Opened(STAGE);
        _Check(unsupported, false);
        Equal(false, unsupported.SoloScene);
    }
}
