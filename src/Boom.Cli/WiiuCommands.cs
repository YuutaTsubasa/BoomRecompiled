using Boom.Formats.Wiiu;

namespace Boom.Cli;

internal static class WiiuCommands
{
    private const int SUCCESS = 0, INSTRUCTION_BYTES = 4;
    private const char LIST_SEPARATOR = ' ';

    private static byte[] _Key(string arg) =>
        File.Exists(arg) ? File.ReadAllBytes(arg) : Convert.FromHexString(arg);

    private static (WudDisc Disc, WudPartition Gm, Fst Fst, byte[] TitleKey) _OpenGame(WuxImage image, string discKey, string commonKey, Action<string>? log)
    {
        const string systemName = "SI", gamePrefix = "GM00050000", ticketPath = "/title.tik";
        const string systemFile = "SI {0} {1} section {2} hash {3}", ticketInfo = "ticket {0} title {1}";
        const int idStart = 2, idEnd = 18, titleId = 0x1DC, idSize = 8;
        var disc = new WudDisc(image, _Key(discKey));
        var parts = disc.ReadPartitions();
        var si = parts.First(p => p.Name == systemName);
        var siFst = disc.ReadFst(si, _Key(discKey));
        siFst.Files.ToList().ForEach(f => log?.Invoke(string.Format(systemFile, f.Path, f.Size, f.Section, siFst.Sections[f.Section].HashType)));

        var gm = parts.First(p => p.Name.StartsWith(gamePrefix, StringComparison.Ordinal));
        var titleHex = gm.Name[idStart..idEnd].ToLowerInvariant();
        FstFile? tik = null;
        siFst.Files.Where(f => f.Path.EndsWith(ticketPath, StringComparison.Ordinal)).ToList().ForEach(f =>
        {
            using var ms = new MemoryStream();
            disc.ReadFile(siFst, f, _Key(discKey), ms);
            var tid = Convert.ToHexStringLower(ms.ToArray().AsSpan(titleId, idSize));
            log?.Invoke(string.Format(ticketInfo, f.Path, tid));
            if (tid == titleHex) tik = f;
        });
        if (tik is null) throw new InvalidDataException($"No ticket for {titleHex}.");

        using var t = new MemoryStream();
        disc.ReadFile(siFst, tik.Value, _Key(discKey), t);
        var titleKey = WudDisc.TitleKeyFromTicket(t.ToArray(), _Key(commonKey));
        var fst = disc.ReadFst(gm, titleKey);
        return (disc, gm, fst, titleKey);
    }

    public static int List(string wux, string discKey, string commonKey, string? filter)
    {
        const int sizeWidth = 12;
        using var image = new WuxImage(wux);
        var (_, gm, fst, _) = _OpenGame(image, discKey, commonKey, Console.WriteLine);
        Console.WriteLine($"{gm.Name}: {fst.Sections.Length} sections, {fst.Files.Count} files, offset factor {fst.OffsetFactor}");
        Enumerable.Range(0, fst.Sections.Length).ToList().ForEach(i =>
            Console.WriteLine($"section {i}: addr 0x{fst.Sections[i].Address:X} size 0x{fst.Sections[i].Size:X} hash {fst.Sections[i].HashType}"));
        fst.Files.Where(f => filter is null || f.Path.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .ToList().ForEach(f => Console.WriteLine($"{f.Size,sizeWidth} s{f.Section} {f.Path}"));
        return SUCCESS;
    }

    public static int RplInfo(string path)
    {
        var rpl = new Rpl(File.ReadAllBytes(path));
        Console.WriteLine($"entry 0x{rpl.Entry:X8}");
        const int indexWidth = 2, nameWidth = 28, sampleImports = 6;
        rpl.Sections.ToList().ForEach(s =>
            Console.WriteLine($"[{s.Index,indexWidth}] {s.Name,-nameWidth} type 0x{s.Type:X8} flags 0x{s.Flags:X} addr 0x{s.Address:X8} size 0x{s.Size:X}"));
        var symbols = rpl.Symbols().ToList();
        symbols.Where(x => x.Section > 0 && x.Section < rpl.Sections.Count && rpl.Sections[x.Section].Type == Rpl.SHT_RPL_IMPORTS)
            .GroupBy(x => rpl.Sections[x.Section].Name).OrderBy(g => g.Key).ToList()
            .ForEach(group => Console.WriteLine($"{group.Key}: {group.Count()} imports, e.g. {string.Join(LIST_SEPARATOR, group.Take(sampleImports).Select(x => x.Name))}"));
        var text = rpl.Sections.Where(x => BitHelper.Executable(x.Flags)).Sum(x => (long)x.Size);
        Console.WriteLine($"executable bytes {text} (~{text / INSTRUCTION_BYTES} instructions), symbols {symbols.Count}, functions {symbols.Count(x => BitHelper.Function(x.Info))}");
        return SUCCESS;
    }

    public static int Symbols(string path, string[] queries)
    {
        var img = new RpxImage(new Rpl(File.ReadAllBytes(path)));
        var sorted = img.Functions.OrderBy(f => f.Address).ToArray();
        const char search = '~';
        const int prefixLength = 1, maxResults = 40, hex = 16;
        Array.ForEach(queries, q =>
        {
            if (q.StartsWith(search))
            {
                sorted.Where(f => f.Name.Contains(q[prefixLength..])).Take(maxResults).ToList()
                    .ForEach(f => Console.WriteLine($"0x{f.Address:X8} +0x{f.Size:X} {f.Name}"));
                return;
            }

            var a = Convert.ToUInt32(q, hex);
            var hit = sorted.LastOrDefault(f => f.Address <= a);
            Console.WriteLine(hit.Name is null ? $"0x{a:X8} ?" : $"0x{a:X8} {hit.Name}+0x{a - hit.Address:X} (size 0x{hit.Size:X})");
        });
        return SUCCESS;
    }

    public static int RpxLoad(string path)
    {
        var img = new RpxImage(new Rpl(File.ReadAllBytes(path)));
        Console.WriteLine($"code 0x{img.CodeStart:X8}-0x{img.CodeEnd:X8} data 0x{img.DataStart:X8}-0x{img.DataEnd:X8}");
        Console.WriteLine($"functions {img.Functions.Count}, total size {img.Functions.Sum(f => (long)f.Size)}, zero-size {img.Functions.Count(f => f.Size == 0)}");
        Console.WriteLine($"imports {img.Imports.Count}, import call sites {img.ImportCalls.Count}, import pointers {img.ImportPointers.Count}");
        var starts = img.Functions.Select(f => f.Address).ToHashSet();
        Console.WriteLine($"code pointers {img.CodePointers.Count}, not a function start {img.CodePointers.Count(p => !starts.Contains(p))}");
        const int sampleFunctions = 5, sizeWidth = 6, noGaps = 0;
        const string relocationCount = "{0}:{1}";
        Console.WriteLine("relocation types: " + string.Join(LIST_SEPARATOR, img.RelocationTypeCounts.OrderBy(k => k.Key)
            .Select(k => string.Format(relocationCount, k.Key, k.Value))));
        var gaps = noGaps;
        img.Functions.Aggregate(img.CodeStart, (previousEnd, function) =>
        {
            if (function.Address > previousEnd) gaps++;
            return Math.Max(previousEnd, function.Address + function.Size);
        });
        Console.WriteLine($"gaps between functions {gaps}");
        img.Functions.Take(sampleFunctions).ToList().ForEach(f => Console.WriteLine($"  0x{f.Address:X8} {f.Size,sizeWidth} {f.Name}"));
        return SUCCESS;
    }

    public static int PpcScan(string path)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var program = new Boom.Ppc.PpcProgram(new RpxImage(new Rpl(File.ReadAllBytes(path))));
        Console.WriteLine($"lifted {program.Insns.Length} words, {program.Functions.Count} functions ({program.Functions.Count(f => f.Secondary)} secondary) in {sw.ElapsedMilliseconds} ms");
        var inFunctions = new bool[program.Insns.Length];
        const int flowWidth = 14, countWidth = 8, maxUndefined = 40;
        program.Functions.Where(f => !f.Secondary && f.End > f.Start).ToList().ForEach(f =>
        {
            var first = (int)((f.Start - program.Image.CodeStart) / INSTRUCTION_BYTES);
            var count = (int)((f.End - f.Start + INSTRUCTION_BYTES - 1) / INSTRUCTION_BYTES);
            inFunctions.AsSpan(first, count).Fill(true);
        });
        var instructions = program.Insns.Where((_, index) => inFunctions[index]);
        instructions.CountBy(l => l.Flow).OrderByDescending(pair => pair.Value).ToList()
            .ForEach(pair => Console.WriteLine($"  {pair.Key,-flowWidth} {pair.Value}"));
        Console.WriteLine("undefined in functions:");
        instructions.Where(l => l.Flow == Boom.Ppc.PpcFlow.Undefined)
            .CountBy(l => l.Note!).OrderByDescending(pair => pair.Value).Take(maxUndefined).ToList()
            .ForEach(pair => Console.WriteLine($"  {pair.Value,countWidth} {pair.Key}"));
        return SUCCESS;
    }

    public static int PpcEmit(string path, string dir, bool splitBuild, bool mobile = false)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var rpx = File.ReadAllBytes(path);
        var image = new RpxImage(new Rpl(rpx));
        var program = new Boom.Ppc.PpcProgram(image);
        var emitter = new Boom.Ppc.PpcEmitter(program, splitBuild, mobile);
        var (bytes, files) = emitter.EmitAll(dir);
        const int bytesPerMiB = 1048576;
        const string runtimeProject = "../../../../Boom.Wiiu.Runtime/Boom.Wiiu.Runtime.csproj";
        var runtime = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, runtimeProject));
        emitter.EmitProject(dir, runtime);
        TitleImage.Prepare(path, rpx, image);
        Console.WriteLine($"{files} files, {bytes / bytesPerMiB} MiB of C#, {emitter.ImportIds.Count} imports used, {sw.ElapsedMilliseconds} ms");
        return SUCCESS;
    }

    public static int Extract(string wux, string discKey, string commonKey, string prefix, string outDir)
    {
        const char separator = '/';
        using var image = new WuxImage(wux);
        var (disc, _, fst, titleKey) = _OpenGame(image, discKey, commonKey, null);
        var files = fst.Files.Where(f => f.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList();
        files.ForEach(f =>
        {
            var target = Path.Combine(outDir, f.Path.TrimStart(separator).Replace(separator, Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var output = File.Create(target);
            disc.ReadFile(fst, f, titleKey, output);
        });
        Console.WriteLine($"extracted {files.Count} files, {files.Sum(f => f.Size)} bytes");
        return SUCCESS;
    }
}
