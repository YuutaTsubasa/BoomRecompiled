using static BitHelper;
using System.Buffers.Binary;

namespace Boom.Ctr;

public static unsafe class Runtime
{
    private const string DEFAULT_TITLE = "Boom Recompiled (3DS)";
    private const string TRACE_OPTION = "BOOM_TRACE";
    private const string ENABLED = "1";
    private const string LOG_OPTION = "--log";
    private const int DATA_OFFSET = 0x30;
    private const int DATA_SIZE_OFFSET = 0x38;
    private const int BSS_OFFSET = 0x3C;
    private const int STACK_SIZE_OFFSET = 0x1C;
    private const int ALIGNMENT_MASK = 0xFFF;
    private const uint PAGE_MASK = 0xFFFu;
    private const uint DEFAULT_STACK = 0x10000u;
    private const int CONFIG_BYTES = 0x00002000;
    private const int TLS_BYTES = 0x00010000;
    private const int VRAM_BYTES = 0x00600000;
    private const int DSP_BYTES = 0x00080000;
    private const string BOOT_TRACE = "[boot] code 0x{0:X8}-0x{1:X8} (bss 0x{2:X}), stack 0x{3:X}";
    private const int PROGRAM_ID_OFFSET = 0x208;
    private const int EXHEADER_OFFSET = 0x200;
    public const uint CODE_BASE = 0x00100000;
    public const uint STACK_TOP = 0x10000000;
    public const uint HEAP_BASE = 0x08000000;
    public const uint LINEAR_HEAP_BASE = 0x14000000;
    public const uint CONFIG_MEMORY = 0x1FF80000;
    public const uint SHARED_PAGE = 0x1FF81000;
    public const uint TLS_BASE = 0x1FF82000;
    public const uint VRAM_BASE = 0x1F000000;
    public const uint DSP_RAM_BASE = 0x1FF00000;

    public static TextWriter? LogFile;
    public static string Title = DEFAULT_TITLE;
    public static readonly bool TRACE_SVC = GameLaunch.Arguments.Contains("--trace-svc");
    private static readonly ManualResetEventSlim EXITED = new(false);
    private static int _exitCode;
    internal static bool Exiting => OperatingSystem.IsIOS() && EXITED.IsSet;

    public static void Log(string line)
    {
        lock (typeof(Runtime))
        {
            Console.WriteLine(line);
            LogFile?.WriteLine(line);
            LogFile?.Flush();
        }
    }

    public static void Exit(int code)
    {
        _exitCode = code;
        DspMixer.FinishDump();
        EXITED.Set();
    }

    public static int Run(byte[] code, byte[] exheader, uint[] addresses, delegate*<Cpu, void>[] entries)
    {
        Guest.Tracing = Environment.GetEnvironmentVariable(TRACE_OPTION) == ENABLED;
        var args = GameLaunch.Arguments;
        var logIndex = Array.IndexOf(args, LOG_OPTION);
        if (logIndex >= 0) LogFile = new StreamWriter(args[logIndex + 1]);

        var ex = exheader.AsSpan();
        var dataAddress = BinaryPrimitives.ReadUInt32LittleEndian(ex[DATA_OFFSET..]);
        var dataSize = BinaryPrimitives.ReadUInt32LittleEndian(ex[DATA_SIZE_OFFSET..]);
        var bss = BinaryPrimitives.ReadUInt32LittleEndian(ex[BSS_OFFSET..]);
        var stackSize = BinaryPrimitives.ReadUInt32LittleEndian(ex[STACK_SIZE_OFFSET..]);

        M.Initialize();
        var imageEnd = Math.Max(CODE_BASE + (uint)code.Length, dataAddress + dataSize + bss);
        M.Map(CODE_BASE, Without(imageEnd - CODE_BASE + ALIGNMENT_MASK, PAGE_MASK));
        code.CopyTo(M.Span(CODE_BASE, code.Length));
        var stack = Math.Max(DEFAULT_STACK, Without(stackSize + ALIGNMENT_MASK, PAGE_MASK));
        M.Map(STACK_TOP - stack, stack);
        Kernel.Committed = Without(imageEnd - CODE_BASE + ALIGNMENT_MASK, PAGE_MASK) + stack;
        M.Map(CONFIG_MEMORY, CONFIG_BYTES);
        M.Map(TLS_BASE, TLS_BYTES);
        M.Map(VRAM_BASE, VRAM_BYTES);
        M.Map(DSP_RAM_BASE, DSP_BYTES);
        ConfigMem.Initialize();
        Log(string.Format(BOOT_TRACE, CODE_BASE, imageEnd, bss, stack));

        Guest.SetFunctions(addresses, entries);
        if (ex.Length >= PROGRAM_ID_OFFSET)
        {
            var id = BinaryPrimitives.ReadUInt64LittleEndian(ex[EXHEADER_OFFSET..]);
            CrystalVisibility.Configure(id is Guest.CRYSTAL_ID or Guest.CRYSTAL_EU_ID, addresses);
            WiiUConnect.Configure(id, imageEnd);
            Launcher.HandheldEvents.Start(id);
            CrystalObserver.Configure(id, code);
            FireObserver.Configure(id, code);
            ScreenComposition.FireAndIce = id is Guest.FIRE_ID or Guest.FIRE_EU_ID;
            if (ScreenComposition.FireAndIce || id is Guest.CRYSTAL_ID or Guest.CRYSTAL_EU_ID)
                MovieSkip.Current = MovieSkip.Create(ScreenComposition.FireAndIce, code, addresses);
            if (MenuStartup.Waiting) Guest.ConfigureIntro(id);
        }

        Guest.SvcHandler = Kernel.Svc;
        using var race = BotRaceService.Start(args);
        Hle.RegisterAll();
        var main = Kernel.StartMain(CODE_BASE, STACK_TOP);
        Display.Run(EXITED, Title, main.Host!);
        Launcher.HandheldEvents.Flush();
        LogFile?.Flush();
        return _exitCode;
    }
}

public static class ConfigMem
{
    private const int MINOR_OFFSET = 0x02;
    private const int CLEAR = 0;
    private const int MAJOR_OFFSET = 0x03;
    private const int KERNEL_MAJOR = 2;
    private const int UPDATE_OFFSET = 0x04;
    private const int UPDATE_FLAG = 0x00000002;
    private const int ENV_OFFSET = 0x14;
    private const int RETAIL = 1;
    private const int UNIT_OFFSET = 0x16;
    private const int MEMORY_TYPE = 0x40;
    private const int APPLICATION_BYTES = 0x04000000;
    private const int APPLICATION_OFFSET = 0x44;
    private const int SYSTEM_OFFSET = 0x48;
    private const int SYSTEM_BYTES = 0x01400000;
    private const int FIRMWARE_OFFSET = 0x60;
    private const int FIRMWARE_VERSION = 0x0000F000;
    private const int SDK_OFFSET = 0x64;
    private const int SDK_VERSION = 0x0000002E;
    private const int WIFI_OFFSET = 0x0E;
    private const int SLIDER_MAX = 0x3F800000;
    private const int POWER_OFFSET = 0x80;
    public static void Initialize()
    {
        var c = Runtime.CONFIG_MEMORY;
        M.W8(c + MINOR_OFFSET, CLEAR);
        M.W8(c + MAJOR_OFFSET, KERNEL_MAJOR);
        M.W32(c + UPDATE_OFFSET, UPDATE_FLAG);
        M.W32(c + ENV_OFFSET, RETAIL);
        M.W8(c + UNIT_OFFSET, KERNEL_MAJOR);
        M.W32(c + MEMORY_TYPE, APPLICATION_BYTES);
        M.W32(c + APPLICATION_OFFSET, APPLICATION_BYTES);
        M.W32(c + SYSTEM_OFFSET, SYSTEM_BYTES);
        M.W32(c + FIRMWARE_OFFSET, FIRMWARE_VERSION);
        M.W32(c + SDK_OFFSET, SDK_VERSION);
        var s = Runtime.SHARED_PAGE;
        M.W32(s + UPDATE_OFFSET, RETAIL);
        M.W8(s + WIFI_OFFSET, CLEAR);
        M.W32(s + FIRMWARE_OFFSET, SLIDER_MAX);
        M.W8(s + POWER_OFFSET, RETAIL);
    }
}
