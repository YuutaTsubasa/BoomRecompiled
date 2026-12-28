using System.Reflection;
using Boom.Formats.Wiiu;

namespace Boom.Wiiu;

public static unsafe partial class Runtime
{
    private delegate delegate*<Cpu, void>[] Entries();

    internal const uint TITLE_HEAP_END = 0x15000000;
    private const string TITLE_CODE_TYPE = "Boom.Generated.Code", TITLE_ADDRESSES = "Addresses";
    private const string TITLE_IMPORTS = "ImportNames";

    public static TitleVideo OpenTitle(RuntimeOptions options, string assemblyPath)
    {
        Options = options;
        var code = Assembly.LoadFrom(assemblyPath).GetType(TITLE_CODE_TYPE, throwOnError: true)!;
        var addresses = (uint[])code.GetField(TITLE_ADDRESSES)!.GetValue(null)!;
        var imports = (string[])code.GetField(TITLE_IMPORTS)!.GetValue(null)!;
        var entries = code.GetMethod(nameof(Entries))!.CreateDelegate<Entries>()();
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
