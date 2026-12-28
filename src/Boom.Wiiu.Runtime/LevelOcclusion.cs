using Boom.Formats.Wiiu;

namespace Boom.Wiiu;

internal sealed class LevelOcclusion
{
    private sealed class Pending(string name, int width, int depth, int height)
    {
        internal readonly string Name = name;
        internal readonly int Width = width, Depth = depth, Height = height;
        internal int Polls = LOAD_POLLS;
    }

    private const string LEVELS = "/content/sonic_crytek/levels/", STREAM = ".wiiu.stream";
    private const string CRATER = LEVELS + "hub02b_craterlake" + STREAM;
    private const string SLOWPOKE = LEVELS + "level05_sunkenruins" + STREAM;
    private const string LAIR = LEVELS + "level10_lyricslair" + STREAM;
    private const string GET_MANAGER = "GetIVisAreaManager__9C3DEngineFv";
    private const string DRAW = "DrawOcclusionAreasIntoCBuffer__15CVisAreaManagerFP11CCullBuffer";
    private const string LAUNCH = "MainMenu_LevelLaunch__19BRB_MainMenuManagerFUiT1b";
    private const int GETTER_SIZE = 12, DRAW_SIZE = 2380, LAUNCH_SIZE = 176;
    private const uint VOLUMES = 48, COUNT = 52, VIEW_DISTANCE = 144, NAME = 168;
    private const uint MIN_X = 8, MIN_Y = 12, MIN_Z = 16, MAX_X = 20, MAX_Y = 24, MAX_Z = 28;
    private const int LEDGE_WIDTH = 46, LEDGE_DEPTH = 64, LEDGE_HEIGHT = 124;
    private const int GATE_WIDTH = 3, GATE_DEPTH = 64, GATE_HEIGHT = 173;
    private const uint WORD = 4, MAX_VOLUMES = 1024;
    private const string LEDGE = "occlarea_occluder.z_11", GATE = "occlarea_occluder.z_16";
    private const int TERMINATOR = 1, LOAD_POLLS = 60, IDLE = 0;
    private const uint NOT_FOUND = 0;
    private const float DISABLED = 0;
    private readonly uint _getter;
    private readonly LairVisibility _lair;
    private Pending? _pending;

    internal LevelOcclusion(IReadOnlyList<RplSymbol> symbols)
    {
        _lair = new(symbols);
        if (symbols.Any(s => s.Name == LAUNCH && s.Size == LAUNCH_SIZE) &&
            symbols.Any(s => s.Name == DRAW && s.Size == DRAW_SIZE))
            _getter = symbols.FirstOrDefault(s => s.Name == GET_MANAGER && s.Size == GETTER_SIZE).Value;
    }

    internal void Opened(string path)
    {
        if (_getter == NOT_FOUND || !path.StartsWith(LEVELS, StringComparison.OrdinalIgnoreCase) ||
            !path.EndsWith(STREAM, StringComparison.OrdinalIgnoreCase)) return;

        _lair.SetLevel(path.Equals(LAIR, StringComparison.OrdinalIgnoreCase));
        Pending? next = null;
        if (path.Equals(CRATER, StringComparison.OrdinalIgnoreCase))
            next = new(LEDGE, LEDGE_WIDTH, LEDGE_DEPTH, LEDGE_HEIGHT);
        else if (path.Equals(SLOWPOKE, StringComparison.OrdinalIgnoreCase))
            next = new(GATE, GATE_WIDTH, GATE_DEPTH, GATE_HEIGHT);
        Volatile.Write(ref _pending, next);
    }

    internal void OnInput()
    {
        _lair.OnInput();
        if (Volatile.Read(ref _pending) is null) return;

        Apply(Guest.HasFunction(_getter) ? Guest.Call(new Cpu(), _getter) : NOT_FOUND);
    }

    private static bool _InHeap(uint address, uint bytes) =>
        address >= Runtime.DEFAULT_HEAP_START && address <= Runtime.DEFAULT_HEAP_END - bytes &&
        address % WORD == 0;

    private static bool _Matches(uint volume, Pending pending)
    {
        if (!_InHeap(volume, NAME + WORD)) return false;

        var name = M.R32(volume + NAME);
        var length = pending.Name.Length + TERMINATOR;
        return _InHeap(name, WORD + (uint)length) && M.ReadCString(name + WORD, length) == pending.Name &&
            Math.Round(M.RF32(volume + MAX_X) - M.RF32(volume + MIN_X)) == pending.Width &&
            Math.Round(M.RF32(volume + MAX_Y) - M.RF32(volume + MIN_Y)) == pending.Depth &&
            Math.Round(M.RF32(volume + MAX_Z) - M.RF32(volume + MIN_Z)) == pending.Height;
    }

    private static uint _Find(uint manager, Pending pending)
    {
        if (!_InHeap(manager, COUNT + WORD)) return NOT_FOUND;

        var count = M.R32(manager + COUNT);
        var list = M.R32(manager + VOLUMES);
        if (count is 0 or > MAX_VOLUMES || !_InHeap(list, count * WORD)) return NOT_FOUND;

        return Enumerable.Range(0, (int)count).Select(i => M.R32(list + (uint)i * WORD))
            .FirstOrDefault(v => _Matches(v, pending));
    }

    internal void Apply(uint manager)
    {
        var pending = Volatile.Read(ref _pending);
        if (pending is null) return;

        var target = _Find(manager, pending);
        if (target == NOT_FOUND && Interlocked.Decrement(ref pending.Polls) > IDLE) return;

        if (Interlocked.CompareExchange(ref _pending, null, pending) != pending || target == NOT_FOUND) return;

        M.WF32(target + VIEW_DISTANCE, DISABLED);
    }
}
