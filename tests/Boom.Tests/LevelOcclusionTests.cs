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
