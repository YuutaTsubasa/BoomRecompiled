using static BitHelper;
using Boom.Formats.Wiiu;

namespace Boom.Wiiu;

public sealed class RuntimeOptions
{
    public required string RpxPath { get; init; }

    public string? WuxPath { get; init; }
    public string? DiscKeyPath { get; init; }
    public string? CommonKeyPath { get; init; }
    public bool TraceImports { get; init; }
    public string? LogPath { get; init; }

    public string? ShaderDumpDir { get; init; }
}

public static unsafe partial class Runtime
{
    private const string IMPORT_NAME = "{0}.{1}";
    private const string BOOT_MESSAGE = "[boot] code 0x{0:X8}-0x{1:X8} data 0x{2:X8}-0x{3:X8} SDA 0x{4:X8} SDA2 0x{5:X8} entry 0x{6:X8}";
    private const string FATAL_ERROR = "[fatal] {0}";
    private const string FATAL_CPU = "[fatal] {0}";
    private const string MISSING_ADDRESS = "[missing] 0x{0:X8}";

    private const uint PAGE_MASK = 0xFFFFu, IMPORT_BASE = 0xC4000000, MEM1_BASE = 0xF4000000;
    private const int PAGE_PADDING = 0xFFFF, MEM2_SIZE = 0x40000000;
    private const int IMPORT_SIZE = 0x01200000, MEM1_SIZE = 0x02000000, HEX_BASE = 16;
    private const int FRAME_ARGUMENT = 2, RANGE_ARGUMENT = 1, WATCHDOG_SECONDS = 10;
    private const string SMALL_DATA = "_SDA_BASE_", SMALL_DATA_2 = "_SDA2_BASE_";
    private const string MOVIE_ADVANCE = "Advance__12GFxMovieRootFfUi";
    private const string FLASH_ADVANCE = "Advance__12CFlashPlayerFf", HEAP_OPTION = "--ghs-heap";
    private const string PROFILE = "--profile", TRACE_CALLS = "--trace-calls-at";
    private const string TRACE_DISPATCH = "--trace-dispatch-at", TRACE_IMPORTS = "--trace-imports-at";
    private const string SCREENSHOT = "--screenshot", PRESS = "--press";
    private const char WINDOW_SEPARATOR = '-', LIST_SEPARATOR = ',', BUTTON_SEPARATOR = '@';

    public static RpxImage Image { get; private set; } = null!;
    internal static LevelOcclusion? Occlusion { get; private set; }
    internal static SplitRoute? Split { get; private set; }
    internal static Audio.MusicCategory? Music { get; private set; }
    internal static StoryCoop? Coop { get; private set; }
    internal static NativeFrameLimit? FrameLimit { get; private set; }
    internal static HubRun? Hub { get; private set; }
    public const string FASTER_HUB = LiveOptions.HUB;
    public const string KNUCKLES_FIX = LiveOptions.KNUCKLES;
    internal static LyricActions? Actions { get; private set; }
    public static void ObserveLyric(Cpu cpu, uint pc) => Actions?.Observe(cpu, pc);
    public static bool KeepKnucklesAttack(uint actor, uint caller)
    {
        var fix = !LanSession.Requested && LiveOptions.Current.KnucklesFix;
        if ((!fix && Actions == null) || Coop?.KeepKnucklesAttack(actor, caller) != true) return false;

        if (!fix) Actions?.Cancelled(actor);
        return fix;
    }
    internal static SlotCompletion? Completion { get; private set; }
    internal static uint RoadNormalCopy { get; private set; }
    private const int MAX_PACED_PROCESSORS = 2;
    internal static uint WorkerWaitReturn { get; private set; }
    public static RuntimeOptions Options { get; private set; } = null!;
    public static uint SdaBase, Sda2Base;

    public const uint MEM2_BASE = 0x10000000;
    public const uint DEFAULT_HEAP_START = 0x12000000;
    public const uint DEFAULT_HEAP_END = 0x4C000000;
    public const uint SYSTEM_AREA_START = 0x4C000000;
    public const uint SYSTEM_AREA_END = 0x50000000;

    private static void _BindImports(IEnumerable<RpxImport> imports) => imports.ToList().ForEach(_BindImport);

    private static void _BindImport(RpxImport import)
    {
        var name = string.Format(IMPORT_NAME, import.Library, import.Name);
        if (import.IsData) M.W32(import.Address, Hle.ThunkAddress(name));
        else Hle.RegisterImportAddress(import.Address, name);
    }

    private static void _ConfigureGameplay(IReadOnlyList<RplSymbol> symbols)
    {
        var live = LanSession.Requested || GameLaunch.Arguments.Contains(LanLive.OPTION);
        LanProbe.DecisionsReady = live && Coop?.PauseProbeSupported == true &&
            LanDecisions.Supported(symbols) && Guest.UseLanDecisions();
        FrameLimit = LanSession.Requested ? null : NativeFrameLimit.Create(symbols);
        Hub = LanSession.Requested ? null : HubRun.Create(symbols);
        Guest.HubReturn = Hub?.ReturnAddress ?? HubRun.DISABLED;
    }

    public static int Run(RuntimeOptions options, uint[] addresses, delegate*<Cpu, void>[] entries, string[] importNames)
    {
        Options = options;
        if (options.LogPath is not null) Log.File = new StreamWriter(options.LogPath) { AutoFlush = true };
        Hle.TraceImports = options.TraceImports;
        Gpu.ShaderDump.Dir = options.ShaderDumpDir;

        Image = new RpxImage(new Rpl(File.ReadAllBytes(options.RpxPath)));
        M.Initialize();
        var codeStart = Without(Image.CodeStart, PAGE_MASK);
        M.Map(codeStart, Without(Image.CodeEnd - codeStart + PAGE_PADDING, PAGE_MASK));
        M.Map(MEM2_BASE, MEM2_SIZE);
        M.Map(IMPORT_BASE, IMPORT_SIZE);
        M.Map(MEM1_BASE, MEM1_SIZE);
        Image.Code.CopyTo(M.Span(Image.CodeStart, Image.Code.Length));
        Image.Data.CopyTo(M.Span(Image.DataStart, Image.Data.Length));

        Guest.SetFunctions(addresses, entries);
        Hle.Bind(importNames);
        _BindImports(Image.Imports.Values);

        var symbols = Image.Rpl.Symbols().ToList();
        if (OperatingSystem.IsLinux() && !OperatingSystem.IsAndroid() && Environment.ProcessorCount <= MAX_PACED_PROCESSORS)
            WorkerWaitReturn = BlockingWorkerPoll.FindWaitReturn(symbols);
        Completion = SlotCompletion.Create(symbols, GameLaunch.Arguments);
        Guest.ScoreDraw = Completion?.DrawReturn ?? SlotCompletion.UNKNOWN;
        Guest.SlotElement = Completion?.Element ?? SlotCompletion.UNKNOWN;
        Occlusion = new(symbols);
        Split = new(symbols);
        Music = Audio.MusicCategory.Create(symbols);
        Coop = new(symbols, LevelProfile.Start);
        Actions = Launcher.LyricEvents.Enabled && LyricHooks.Supported(symbols) ? new() : null;
        PhotoCamera.Configure(symbols);
        CraterTalk.Configure(symbols);
        _ConfigureGameplay(symbols);
        RoadNormalCopy = RoadNormal.CopyReturn(symbols);
        symbols.ForEach(sym =>
        {
            if (sym.Name == SMALL_DATA) SdaBase = sym.Value;
            else if (sym.Name == SMALL_DATA_2) Sda2Base = sym.Value;
            else if (MenuStartup.Waiting && sym.Name == MOVIE_ADVANCE) Guest.MovieAdvance = sym.Value;
            else if (MenuStartup.Waiting && sym.Name == FLASH_ADVANCE) Guest.FlashAdvance = sym.Value;
        });

        Log.Write(string.Format(BOOT_MESSAGE, Image.CodeStart, Image.CodeEnd, Image.DataStart, Image.DataEnd, SdaBase, Sda2Base, Image.Rpl.Entry));

        SystemHeap.Initialize(SYSTEM_AREA_START, SYSTEM_AREA_END);
        Coreinit.Initialize();
        var args = GameLaunch.Arguments;
        var heapArg = Array.IndexOf(args, HEAP_OPTION);
        if (heapArg >= 0) Hle.HeapCheck = Convert.ToUInt32(args[heapArg + 1], HEX_BASE);

        GameLaunch.OptionIndices(args).ToList().ForEach(i => _Configure(args, i));
        Threads.StartWatchdog(WATCHDOG_SECONDS);
        try { return Threads.RunMain(Image.Rpl.Entry, Launcher.LyricEvents.Enabled ? cpu => Launcher.LyricEvents.LoadSound(cpu, symbols) : null); }
        finally
        {
            Completion = null;
            Coop = null;
            Actions = null;
            FrameLimit = null;
            Hub = null;
            Guest.HubReturn = HubRun.DISABLED;
            Split = null;
            Occlusion = null;
            RoadNormalCopy = RoadNormal.UNKNOWN;
            WorkerWaitReturn = BlockingWorkerPoll.DISABLED;
            Fs.CloseContent();
        }
    }

    private static (int Start, int End) _Range(string value)
    {
        var range = value.Split(WINDOW_SEPARATOR);
        return (int.Parse(range[0]), int.Parse(range[^1]));
    }

    private static void _Configure(string[] args, int i)
    {
        var value = args[i + 1];
        switch (args[i])
        {
            case PROFILE: FunctionTrace.StartSampler(); break;
            case TRACE_CALLS: Display.CALL_WINDOWS.Add(_Range(value)); break;
            case TRACE_DISPATCH: Display.DISPATCH_WINDOWS.Add(_Range(value)); break;
            case TRACE_IMPORTS: (Display.TraceImportsFrom, Display.TraceImportsTo) = _Range(value); break;
            case SCREENSHOT when i + FRAME_ARGUMENT < args.Length:
                Display.ScreenshotPath = value;
                Array.ForEach(args[i + FRAME_ARGUMENT].Split(LIST_SEPARATOR), f => Display.SCREENSHOT_FRAMES.Add(int.Parse(f)));
                break;
            case PRESS:
                var button = value.Split(BUTTON_SEPARATOR);
                var (start, end) = _Range(button[RANGE_ARGUMENT]);
                Display.PRESSES.Add((start, end, Display.ButtonByName(button[0])));
                break;
        }
    }

    public static void Report(Exception e, Cpu? c)
    {
        Log.Write(string.Format(FATAL_ERROR, e.Message));
        if (c is not null) Log.Write(string.Format(FATAL_CPU, c.Dump()));
        Log.Write(e.StackTrace ?? string.Empty);
        Guest.MISSING.Distinct().ToList().ForEach(m => Log.Write(string.Format(MISSING_ADDRESS, m)));
    }
}

internal static class SystemHeap
{
    private const int DEFAULT_ALIGNMENT = 0x40;

    private static uint _next, _end;
    private static readonly object GATE = new();

    public static void Initialize(uint start, uint end) { _next = start; _end = end; }

    public static uint Alloc(uint size, uint align = DEFAULT_ALIGNMENT)
    {
        lock (GATE)
        {
            var a = Without(_next + align - 1, align - 1);
            if (a + size > _end) throw new OutOfMemoryException("System area exhausted.");

            _next = a + size;
            M.Span(a, (int)size).Clear();
            return a;
        }
    }
}
