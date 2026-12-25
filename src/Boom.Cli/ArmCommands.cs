using Boom.Arm;
using Boom.Formats.Ctr;

namespace Boom.Cli;

internal static partial class Commands
{
    private static (CodeImage Image, ExHeader Ex) _LoadCode(string dir)
    {
        var ex = new ExHeader(File.ReadAllBytes(Path.Combine(dir, EX_HEADER)));
        var code = File.ReadAllBytes(Path.Combine(dir, EXECUTABLE));
        return (new CodeImage(code, ex.Text.Address, ex.Text.Address + ex.Text.Size), ex);
    }

    public static int Disassemble(string dir, uint address, int count, bool thumb)
    {
        var (image, _) = _LoadCode(dir);
        if (count <= 0) return SUCCESS;

        Enumerable.Range(0, count).Aggregate(address, (a, _) =>
        {
            var l = thumb ? ThumbLifter.Lift(image, a) : ArmLifter.Lift(image, a);
            Console.WriteLine($"{a:X8} {(l.IsConditional ? $"[c{l.Cond}] " : "")}{l.Flow,-FLOW_WIDTH} {(l.Target != 0 ? $"->{l.Target:X8} " : "")}{l.Code}");
            return a + (uint)l.Size;
        });
        return SUCCESS;
    }

    private const int FLOW_WIDTH = 12, GROUP_WIDTH = 13, COUNT_WIDTH = 7;
    private const int EMPTY_LENGTH = 0, WORD = 4, DECODE_WINDOW = 6, TEXT_POOL_WINDOW = 64;

    private static IEnumerable<uint> _Words(uint start, int length) =>
        Enumerable.Range(0, int.Max(length, EMPTY_LENGTH) / WORD).Select(i => start + (uint)(i * WORD));

    private static bool _Decodes(CodeImage image, uint pointer, int remaining)
    {
        var thumb = BitHelper.Thumb(pointer);
        var address = BitHelper.Instruction(pointer);
        if ((!thumb && !BitHelper.Aligned(pointer)) || !image.InText(address)) return false;

        bool Valid(uint at, int budget)
        {
            if (budget == 0) return true;

            var instruction = thumb ? ThumbLifter.Lift(image, at) : ArmLifter.Lift(image, at);
            return instruction.Flow switch
            {
                Flow.Undefined => false,
                Flow.Return or Flow.Jump or Flow.IndirectJump => true,
                _ => Valid(instruction.NextAddress, budget - 1)
            };
        }

        return Valid(address, remaining);
    }

    private static void _TextPools(CodeImage image, ExHeader ex, List<uint> seeds)
    {
        bool Candidate(uint value)
        {
            if (BitHelper.Thumb(value)) return _Decodes(image, value, DECODE_WINDOW);

            return BitHelper.Aligned(value) && image.InText(value)
                && BitHelper.Unconditional(image.Read32(value)) && _Decodes(image, value, TEXT_POOL_WINDOW);
        }

        var before = seeds.Count;
        seeds.AddRange(_Words(image.Base, (int)ex.Text.Size).Select(image.Read32).Where(Candidate));
        var poolArm = seeds.Skip(before).Count(value => !BitHelper.Thumb(value));
        Console.WriteLine($"arm pointers in text pools: {poolArm}");
    }

    private static void _RelativeTables(CodeImage image, IEnumerable<uint> words, List<uint> seeds)
    {
        const int minimumRun = 3;
        var before = seeds.Count;
        var run = new List<uint>();

        void Flush()
        {
            if (run.Count >= minimumRun) seeds.AddRange(run);
            run.Clear();
        }

        words.Aggregate(run, (entries, address) =>
        {
            var target = address + image.Read32(address);
            if (_Decodes(image, target, DECODE_WINDOW)) entries.Add(target);
            else if (entries.Count > 0) Flush();
            return entries;
        });
        Flush();
        var relative = seeds.Count - before;
        Console.WriteLine($"self-relative table entries: {relative}");
    }

    public static int Scan(string dir)
    {
        const string seedFile = "seeds.txt";
        const string emitVariable = "BOOM_EMIT", assemblyVariable = "BOOM_ASSEMBLY", defaultAssembly = "ShatteredCrystal";
        return Scan(dir, Environment.GetEnvironmentVariable(emitVariable),
            Environment.GetEnvironmentVariable(assemblyVariable) ?? defaultAssembly, Path.Combine(dir, seedFile));
    }

    public static int Scan(string dir, string? outDir, string assemblyName, string? extra = null)
    {
        const string thumbPrefix = "T ", armPrefix = "A ";
        const string runtimeProject = "../../../../Boom.Ctr.Runtime/Boom.Ctr.Runtime.csproj";
        const int maxUndefined = 30, bytesPerMiB = 1048576;
        var (image, ex) = _LoadCode(dir);
        var seeds = new List<uint> { ex.Text.Address };
        var dataWords = _Words(ex.ReadOnly.Address, image.Bytes.Length - (int)(ex.ReadOnly.Address - image.Base));
        seeds.AddRange(dataWords.Select(image.Read32).Where(value => image.InText(BitHelper.Instruction(value))
            && (BitHelper.Thumb(value) || BitHelper.Aligned(value))));
        _TextPools(image, ex, seeds);
        _RelativeTables(image, dataWords, seeds);
        GameProfiles.AddEntries(image, ex, seeds);

        if (File.Exists(extra))
        {
            Array.ForEach(File.ReadAllLines(extra), line =>
            {
                if (uint.TryParse(line.Trim(), System.Globalization.NumberStyles.HexNumber, null, out var s)) seeds.Add(s);
            });
        }

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var d = new ArmDiscovery(image, seeds);
        var arm = d.Insns.Values.Count(l => !l.Thumb);
        var thumb = d.Insns.Values.Count(l => l.Thumb);
        Console.WriteLine($"seeds {seeds.Count}, functions {d.Functions.Count}, instructions {d.Insns.Count} (arm {arm}, thumb {thumb}), bytes covered {d.Insns.Values.Sum(l => l.Size)} of {ex.Text.Size}, mode conflicts {d.Conflicts.Count}, switch targets {d.SwitchTargets}, adr targets {d.AdrTargets}, after-return {d.AfterReturn}, {sw.ElapsedMilliseconds} ms");
        d.Insns.Values.GroupBy(l => l.Flow).OrderByDescending(g => g.Count()).ToList()
            .ForEach(g => Console.WriteLine($"  {g.Key,-GROUP_WIDTH} {g.Count()}"));
        Console.WriteLine("undefined:");
        d.Insns.Values.Where(l => l.Flow == Flow.Undefined)
            .GroupBy(l => (l.Thumb ? thumbPrefix : armPrefix) + l.Note)
            .OrderByDescending(g => g.Count()).Take(maxUndefined).ToList()
            .ForEach(g => Console.WriteLine($"  {g.Count(),COUNT_WIDTH} {g.Key}  e.g. {g.First().Address:X8}"));
        if (outDir is not null)
        {
            var (bytes, files) = new ArmEmitter(d).EmitAll(outDir);
            var runtime = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, runtimeProject));
            ArmEmitter.EmitProject(outDir, runtime, assemblyName);
            Console.WriteLine($"emitted {files} files, {bytes / bytesPerMiB} MiB");
        }

        return SUCCESS;
    }
}
