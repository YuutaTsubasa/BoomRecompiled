using System.Reflection;
using Boom.Formats.Wiiu;

namespace Boom.Wiiu;

public static unsafe partial class Runtime
{
    internal const uint TITLE_HEAP_END = 0x15000000;
    private delegate delegate*<Cpu, void>[] Entries();

    // Only called in a dedicated worker. Load the same function table as the
    // generated entry point, without entering the game or starting its display.
    public static TitleVideo OpenTitle(RuntimeOptions options, string assemblyPath)
    {
        Options = options;
        var code = Assembly.LoadFrom(assemblyPath).GetType("Boom.Generated.Code", throwOnError: true)!;
        var addresses = (uint[])code.GetField("Addresses")!.GetValue(null)!;
        var imports = (string[])code.GetField("ImportNames")!.GetValue(null)!;
        var entries = code.GetMethod("Entries")!.CreateDelegate<Entries>()();
        var (info, data) = TitleImage.Load(options.RpxPath);
        if (addresses.Length != entries.Length || info.DataStart != MEM2_BASE ||
            data.Length > DEFAULT_HEAP_START - MEM2_BASE)
            throw new InvalidDataException("Incompatible local Rise of Lyric build.");

        M.Initialize();
        M.Map(MEM2_BASE, TITLE_HEAP_END - MEM2_BASE);
        M.Map(SYSTEM_AREA_START, SYSTEM_AREA_END - SYSTEM_AREA_START);
        M.Map(IMPORT_BASE, IMPORT_SIZE);
        M.Map(MEM1_BASE, MEM1_SIZE);
        data.Span.CopyTo(M.Span(info.DataStart, data.Length));
        Guest.SetFunctions(addresses, entries);
        Hle.Bind(imports);
        _BindImports(info.Imports);
        SdaBase = info.Sda;
        Sda2Base = info.Sda2;
        SystemHeap.Initialize(SYSTEM_AREA_START, SYSTEM_AREA_END);
        Coreinit.Initialize();
        try { return new TitleVideo(Threads.TitleThread(), info.Symbols); }
        catch { Fs.CloseContent(); throw; }
    }
}
