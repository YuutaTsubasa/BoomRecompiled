using Boom.Formats.Wiiu;
using Boom.Wiiu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class LevelOcclusionTests
{
    private const string CRATER = "/content/sonic_crytek/levels/hub02b_craterlake.wiiu.stream";
    private const string SLOWPOKE = "/content/sonic_crytek/levels/level05_sunkenruins.wiiu.stream";
    private const string GATE = "occlarea_occluder.z_16";
    private const float GATE_WIDTH = 3.16f, GATE_DEPTH = 63.59f, GATE_HEIGHT = 173.46f;
    private const int LOAD_POLLS = 60;
    private const string NEXT = "/content/sonic_crytek/levels/hub02_seasidevillage.wiiu.stream";
    private const string NAME = "occlarea_occluder.z_11";
    private const string OTHER_NAME = NAME + "0";
    private const uint MANAGER = Runtime.DEFAULT_HEAP_START;
    private const uint LIST = MANAGER + 256, OTHER = LIST + 256, TARGET = OTHER + 256;
    private const uint VOLUMES = 48, COUNT = 52, VIEW_DISTANCE = 144, STRING = 168, WORD = 4;
    private const uint MAX_X = 20, MAX_Y = 24, MAX_Z = 28;
    private const int WIDTH = 46, DEPTH = 64, HEIGHT = 124;
    private const uint NAME_BASE = 192, PAGE_SIZE = 65536;
    private const uint VOLUME_COUNT = 2;
    private const float ORIGINAL = 2.5f, FLAT_HEIGHT = 0;
    private const double DISABLED = 0;
    private static readonly RplSymbol[] SYMBOLS =
    [
        new("GetIVisAreaManager__9C3DEngineFv", 1, 12, 0, 0),
        new("DrawOcclusionAreasIntoCBuffer__15CVisAreaManagerFP11CCullBuffer", 2, 2380, 0, 0),
        new("MainMenu_LevelLaunch__19BRB_MainMenuManagerFUiT1b", 3, 176, 0, 0)
    ];

    private static void _Volume(uint address, string name)
    {
        M.WF32(address + MAX_X, WIDTH);
        M.WF32(address + MAX_Y, DEPTH);
        M.WF32(address + MAX_Z, HEIGHT);
        M.WF32(address + VIEW_DISTANCE, ORIGINAL);
        M.W32(address + STRING, address + NAME_BASE);
        M.WriteCString(address + NAME_BASE + WORD, name);
    }

    private static void _Setup()
    {
        M.Initialize();
        M.Map(MANAGER, PAGE_SIZE);
        M.W32(MANAGER + VOLUMES, LIST);
        M.W32(MANAGER + COUNT, VOLUME_COUNT);
        M.W32(LIST, OTHER);
        M.W32(LIST + WORD, TARGET);
    }

    internal static void Visibility()
    {
        _Setup();
        _Volume(OTHER, OTHER_NAME);
        _Volume(TARGET, NAME);

        var unknown = new LevelOcclusion(SYMBOLS[..^1]);
        unknown.Opened(CRATER);
        unknown.Apply(MANAGER);
        Equal((double)ORIGINAL, M.RF32(TARGET + VIEW_DISTANCE));

        var fix = new LevelOcclusion(SYMBOLS);
        fix.Opened(CRATER);
        fix.Opened(NEXT);
        fix.Apply(MANAGER);
        Equal((double)ORIGINAL, M.RF32(TARGET + VIEW_DISTANCE));

        fix.Opened(CRATER);
        fix.Apply(uint.MaxValue);
        M.W32(MANAGER + COUNT, uint.MaxValue);
        fix.Apply(MANAGER);
        Equal((double)ORIGINAL, M.RF32(TARGET + VIEW_DISTANCE));
        M.W32(MANAGER + COUNT, VOLUME_COUNT);
        M.WF32(TARGET + MAX_Z, FLAT_HEIGHT);
        fix.Apply(MANAGER);
        Equal((double)ORIGINAL, M.RF32(TARGET + VIEW_DISTANCE));
        M.WF32(TARGET + MAX_Z, HEIGHT);
        fix.Apply(MANAGER);
        Equal(DISABLED, M.RF32(TARGET + VIEW_DISTANCE));
        Equal((double)ORIGINAL, M.RF32(OTHER + VIEW_DISTANCE));

        _Volume(TARGET, NAME);
        fix.Apply(MANAGER);
        Equal((double)ORIGINAL, M.RF32(TARGET + VIEW_DISTANCE));
    }

    private static readonly RplSymbol[] LAIR_SYMBOLS =
    [
        .. SYMBOLS,
        new("GetCurrentCamera__9C3DEngineFv", 0x024B9B80, 12, 0, 0),
        new("GetCVars__9C3DEngineSFv", 0x024B9FD0, 12, 0, 0)
    ];
    private const string LAIR = "/content/sonic_crytek/levels/level10_lyricslair.wiiu.stream";
    private const uint CAMERA_PAGE = 0x10BF0000, VARIABLES_PAGE = 0x10650000;
    private const uint CAMERA = CAMERA_PAGE + 0x48EC, VARIABLES = VARIABLES_PAGE + 0x3764;
    private const uint PORTALS = MANAGER + 328, X = 12, Y = 28, Z = 44, FORWARD_Z = 36;
    private const uint NORMAL = 1, DEBUG = 2;
    private const float BOARD_TILT = -0.44f, WALK_TILT = -0.34f, JUMP_Z = 102.4f;
    private const float BOARD_X = 1040.53f, BOARD_Y = 918.93f, BOARD_Z = 100.81f, CONSOLE_Z = 98.33f;

    internal static void SimonBoard()
    {
        _Setup();
        M.Map(CAMERA_PAGE, PAGE_SIZE);
        M.Map(VARIABLES_PAGE, PAGE_SIZE);
        M.W32(VARIABLES, MANAGER);
        M.W32(PORTALS, NORMAL);
        M.WF32(CAMERA + FORWARD_Z, BOARD_TILT);
        M.WF32(CAMERA + X, BOARD_X);
        M.WF32(CAMERA + Y, BOARD_Y);
        M.WF32(CAMERA + Z, BOARD_Z);
        var unknown = new LevelOcclusion(SYMBOLS);
        unknown.Opened(LAIR);
        unknown.OnInput();
        Equal((double)NORMAL, M.R32(PORTALS));

        var fix = new LevelOcclusion(LAIR_SYMBOLS);
        fix.Opened(NEXT);
        fix.OnInput();
        Equal((double)NORMAL, M.R32(PORTALS));
        M.WF32(CAMERA + Z, CONSOLE_Z);
        fix.Opened(LAIR.ToUpperInvariant());
        fix.OnInput();
        Equal((double)NORMAL, M.R32(PORTALS));
        M.WF32(CAMERA + Z, BOARD_Z);
        M.WF32(CAMERA + FORWARD_Z, WALK_TILT);
        fix.OnInput();
        Equal((double)NORMAL, M.R32(PORTALS));
        M.WF32(CAMERA + FORWARD_Z, BOARD_TILT);
        fix.OnInput();
        Equal(DISABLED, M.R32(PORTALS));
        fix.OnInput();
        Equal((double)NORMAL, M.R32(PORTALS));
        M.WF32(CAMERA + Z, JUMP_Z);
        fix.OnInput();
        M.WF32(CAMERA + Z, BOARD_Z);
        fix.OnInput();
        Equal((double)NORMAL, M.R32(PORTALS));

        M.WF32(CAMERA + Z, CONSOLE_Z);
        fix.OnInput();
        M.WF32(CAMERA + Z, BOARD_Z);
        fix.OnInput();
        Equal(DISABLED, M.R32(PORTALS));
        fix.Opened(NEXT);
        fix.OnInput();
        Equal((double)NORMAL, M.R32(PORTALS));
        fix.Opened(LAIR);
        M.W32(PORTALS, DEBUG);
        fix.OnInput();
        Equal((double)DEBUG, M.R32(PORTALS));
    }

    internal static void SlowpokeGate()
    {
        _Setup();
        _Volume(OTHER, NAME);
        _Volume(TARGET, GATE);
        var fix = new LevelOcclusion(SYMBOLS);
        fix.Opened(SLOWPOKE);
        fix.Apply(MANAGER);
        Equal((double)ORIGINAL, M.RF32(TARGET + VIEW_DISTANCE));
        Equal((double)ORIGINAL, M.RF32(OTHER + VIEW_DISTANCE));

        M.WF32(TARGET + MAX_X, GATE_WIDTH);
        M.WF32(TARGET + MAX_Y, GATE_DEPTH);
        M.WF32(TARGET + MAX_Z, GATE_HEIGHT);
        fix.Opened(CRATER);
        fix.Apply(MANAGER);
        Equal((double)ORIGINAL, M.RF32(TARGET + VIEW_DISTANCE));
        Equal(DISABLED, M.RF32(OTHER + VIEW_DISTANCE));

        fix.Opened(SLOWPOKE);
        fix.Opened(NEXT);
        fix.Apply(MANAGER);
        Equal((double)ORIGINAL, M.RF32(TARGET + VIEW_DISTANCE));

        fix.Opened(SLOWPOKE);
        Array.ForEach(Enumerable.Repeat(uint.MaxValue, LOAD_POLLS).ToArray(), fix.Apply);
        fix.Apply(MANAGER);
        Equal((double)ORIGINAL, M.RF32(TARGET + VIEW_DISTANCE));

        _Volume(OTHER, NAME);
        fix.Opened(SLOWPOKE.ToUpperInvariant());
        fix.Apply(MANAGER);
        Equal(DISABLED, M.RF32(TARGET + VIEW_DISTANCE));
        Equal((double)ORIGINAL, M.RF32(OTHER + VIEW_DISTANCE));
        M.WF32(TARGET + VIEW_DISTANCE, ORIGINAL);
        fix.Apply(MANAGER);
        Equal((double)ORIGINAL, M.RF32(TARGET + VIEW_DISTANCE));
    }
}
