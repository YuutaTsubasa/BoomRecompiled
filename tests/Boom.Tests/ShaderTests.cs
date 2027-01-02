using System.Diagnostics;
using Boom.Ctr.Gpu;
using Boom.Wiiu.Gpu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static partial class ShaderTests
{
    internal const string VALIDATE_OPTION = "--validate-shaders";
    private const string VERTEX = "test.vert", FRAGMENT = "test.frag";
    private const string GLSLANG = "glslangValidator", VALIDATOR = "spirv-val";
    private const string TARGET = "--target-env", VULKAN_ENV = "vulkan1.0";
    private const string LINK = "-l", VULKAN = "-V", VERTEX_MODULE = "vert.spv", FRAGMENT_MODULE = "frag.spv";
    private const string VERTEX_INDEX = "#define BOOM_VERTEX gl_VertexIndex";
    private const string INSTANCE_INDEX = "#define BOOM_INSTANCE gl_InstanceIndex";
    private const string SAMPLERS = "set = 1, binding = slot";

    private static (string Vs, string Ps) _Pica()
    {
        const uint dp4 = 0x08000000, dph = 0x0C200000, end = 0x88000000, enableTextures = 7, identity = 0x36F;
        const int registers = 0x300, textureConfig = 0x80, entry = 0;
        var state = new uint[registers];
        state[textureConfig] = enableTextures;
        return (PicaShader.Translate([dp4, dph, end], [identity], entry, []), PicaFragment.Generate(state));
    }

    private static ShaderPair _Gx2()
    {
        const uint fetch = 0x09800000, export = 0x13800688, exportDone = 0x14200688;
        const uint position = 0xA03C, varying = 0x4000, texture = 0x00800000, sample = 0x10;
        const uint empty = 0, textureSlot = 2, count = 1, instance = 1;
        const uint location = 0, buffer = 0, offset = 0, nativeEndian = 0;
        const uint rgba = 0x00010203, float4 = 0x13, unusedSemantics = 0xFFFFFF00;
        const int inputs = 16, outputs = 3, semantics = 4, vertexRegisters = 18, divisor = 2;
        var vs = new uint[vertexRegisters];
        vs[inputs] = count;
        vs[outputs] = count;
        vs[semantics] = unusedSemantics;
        return new ShaderPair
        {
            VsCode = [empty, fetch, position, export, varying, exportDone],
            PsCode = [textureSlot, texture, empty, exportDone, sample, empty, empty, empty],
            VsRegs = vs,
            PsRegs = [empty, empty, empty, empty, count, location],
            Attribs = [new(location, buffer, offset, float4, instance, divisor, rgba, nativeEndian)],
            VsTex = [],
            PsTex = [TexKind.Tex2D]
        };
    }

    internal static void PicaInterface()
    {
        const string lastOutput = "layout(location = 4) out vec4 vView";
        const string lastInput = "layout(location = 4) in vec4 vView";
        const string lookup = "vtx[BOOM_VERTEX", lut = "BOOM_SAMPLER(4) uniform sampler2D lightLut";
        var (vs, ps) = _Pica();
        const string dot4 = "vec4(picaDot4(", homogeneous = "vec4(picaDot4(vec4(";
        Equal(true, vs.Replace(homogeneous, string.Empty).Contains(dot4));
        Equal(true, vs.Contains(homogeneous));
        Equal(true, vs.Contains(VERTEX_INDEX));
        Equal(true, vs.Contains(lookup));
        Equal(true, ps.Contains(lut));
        Equal(true, vs.Contains(lastOutput));
        Equal(true, ps.Contains(lastInput));
        Equal(true, ps.Contains(SAMPLERS));
    }

    internal static void Gx2Interface()
    {
        const string strides = "set = 2, binding = 0", alpha = "set = 2, binding = 1";
        const string fetch = "BOOM_INSTANCE / 2", sampler = "BOOM_SAMPLER(0) uniform sampler2D";
        var (vs, ps, vi, pi) = ShaderDecompiler.Translate(_Gx2());
        Equal(false, vi.Unsupported.Any());
        Equal(false, pi.Unsupported.Any());
        const int single = 1;
        Equal(single, vi.VertexBuffers.Length);
        Equal(single, pi.Textures.Length);
        Equal(true, vs.Contains(INSTANCE_INDEX));
        Equal(true, vs.Contains(fetch));
        Equal(true, ps.Contains(sampler));
        Equal(true, vs.Contains(strides));
        Equal(true, ps.Contains(alpha));
        Equal(true, ps.Contains(SAMPLERS));
    }

    internal static void StagePairing()
    {
        const int small = 2, available = 4;
        const byte marker = 42;
        const string driver = "pair", vertex = "vertex", fragment = "fragment", source = "source";
        var work = Directory.CreateTempSubdirectory();
        var worker = new StageWorker();
        try
        {
            var cache = new ProgramCache(work.FullName, driver, stages: true);
            var pixel = cache.Key(fragment, source);
            var other = cache.Key(vertex, source);
            var seen = new HashSet<string> { pixel };
            StageWorker.Result? Compile() => new(pixel, [marker]);
            bool Start(int count = available) => worker.StartPixel(count, pixel, seen, Compile);

            Equal(false, Start());
            seen.Clear();
            Equal(false, Start(small));
            Equal(true, worker.TryStart(() => null));
            Equal(false, Start());
            worker.Finish();
            Equal(true, worker.Take(pixel) == null);

            Equal(true, Start());
            Equal(false, worker.TryStart(Compile));
            worker.Finish();
            Equal(false, Start());
            Equal(true, worker.Take(other) == null);
            Equal(marker, worker.Take(pixel)!.Single());
            Equal(true, worker.Take(pixel) == null);
            Equal(true, Start());
            worker.Clear();
            Equal(true, worker.Take(pixel) == null);

            using var release = new ManualResetEventSlim();
            const int timeoutMs = 5000;
            Equal(true, worker.TryStart(() => release.Wait(timeoutMs) ? new(other, [marker]) : null));
            try
            {
                Equal(true, worker.Take(other) == null);
                Equal(false, Start());
            }
            finally { release.Set(); }

            Equal(true, SpinWait.SpinUntil(() => !worker.Busy, timeoutMs));
            Equal(true, worker.Take(pixel) == null);
            Equal(true, Start());
            Equal(marker, worker.Take(other)!.Single());
            Equal(true, SpinWait.SpinUntil(() => !worker.Busy, timeoutMs));
            Equal(marker, worker.Take(pixel)!.Single());
            Equal(true, worker.Take(pixel) == null);

            Equal(false, worker.TryStart());
            Equal(true, worker.TryStart(Compile, () => null, () => new(other, [marker])));
            Equal(false, worker.TryStart(Compile));
            worker.Finish();
            Equal(marker, worker.Take(other)!.Single());
            Equal(marker, worker.Take(pixel)!.Single());
            Equal(true, worker.Take(pixel) == null);

            File.WriteAllBytes(pixel, [marker]);
            Equal(false, Start());
        }
        finally
        {
            worker.Clear();
            work.Delete(true);
        }
    }

    internal static void StageWriteOrder()
    {
        const int count = 40, first = 0;
        const uint format = 1;
        const string driver = "test", vertex = "vertex", fragment = "fragment", source = "source";
        var work = Directory.CreateTempSubdirectory();
        var writes = new StageWrites();
        try
        {
            var cache = new ProgramCache(work.FullName, driver, stages: true);
            var shared = cache.Key(vertex, source);
            var original = cache.Key(fragment, source);
            byte[] buffer = [first];
            writes.Enqueue(cache, original, format, buffer);
            Array.ForEach(Enumerable.Range(first, count).ToArray(), index =>
            {
                buffer[first] = (byte)index;
                writes.Enqueue(cache, shared, format, buffer);
            });
            buffer[first] = byte.MaxValue;
            writes.Flush();
            Equal((byte)first, ProgramCache.Read(original, out var stage)![first]);
            Equal(format, stage);
            Equal((byte)(count - 1), ProgramCache.Read(shared, out _)![first]);
            writes.Enqueue(cache, shared, format, buffer);
            writes.Flush();
            Equal(byte.MaxValue, ProgramCache.Read(shared, out _)![first]);
        }
        finally
        {
            writes.Flush();
            work.Delete(true);
        }
    }

    internal static void Gx2SignedZero()
    {
        const string magnitude = "const uint magnitudeMask = 0x7FFFFFFFu;";
        const string left = "(floatBitsToUint(a) & magnitudeMask) == 0u";
        const string right = "(floatBitsToUint(b) & magnitudeMask) == 0u";
        const string product = "(zeroA || zeroB) ? 0.0 : a * b";
        var (vs, ps, _, _) = ShaderDecompiler.Translate(_Gx2());
        Array.ForEach(new[] { vs, ps }, source =>
        {
            Equal(true, source.Contains(magnitude));
            Equal(true, source.Contains(left));
            Equal(true, source.Contains(right));
            Equal(true, source.Contains(product));
        });
    }

    internal static void RestoredProgramVisit()
    {
        const uint restoredProgram = 42, otherProgram = 43;
        var restored = new ProgramCache.RestoredPrograms();
        restored.Loaded(restoredProgram);
        restored.Used(otherProgram);
        Equal(false, restored.PreferBinaries(true));
        restored.Used(restoredProgram);
        Equal(true, restored.PreferBinaries(true));
        restored.Used(otherProgram);
        Equal(true, restored.PreferBinaries(true));
        Equal(false, restored.PreferBinaries(false));
        Equal(false, restored.PreferBinaries(true));
    }

    internal static void Gx2ProgramCache()
    {
        const string driver = "gl", upgrade = "new driver", vertex = "vs", pixel = "ps";
        const uint format = 123;
        const byte first = 1, second = 3, last = 5, changed = 42;
        byte[] binary = [first, second, last];
        var work = Directory.CreateTempSubdirectory();
        try
        {
            var stages = new ProgramCache(work.FullName, driver, stages: true);
            var stage = stages.Key(vertex, pixel);
            stages.Write(stage, format, binary);
            Equal(true, binary.SequenceEqual(ProgramCache.Read(stage, out var stageType)!));
            Equal(format, stageType);
            Equal(false, stage == stages.Key(pixel, vertex));
            Equal(false, new ProgramCache(work.FullName, driver, stages: true).Pending.Any());
            var cache = new ProgramCache(work.FullName, driver);
            Equal(false, stage == cache.Key(vertex, pixel));
            Equal(false, cache.Pending.Any());
            var key = cache.Key(vertex, pixel);
            var other = cache.Key(pixel, vertex);
            Equal(false, key == other);
            Equal(false, key == new ProgramCache(work.FullName, upgrade).Key(vertex, pixel));
            Equal(true, ProgramCache.Read(key, out _) == null);
            cache.Write(key, format, binary);
            var warm = new ProgramCache(work.FullName, driver);
            Equal(key, warm.Pending.Single());
            Equal(true, binary.SequenceEqual(ProgramCache.Read(key, out var restored)!));
            Equal(format, restored);

            const string lf = "a\nb\n", mixed = "a\r\nb\n", different = "a\nc\n", joined = "ab\n";
            var canonical = cache.Key(lf, lf);
            cache.Write(canonical, format, binary);
            Equal(canonical, warm.Key(mixed, lf));
            Equal(canonical, warm.Key(lf, mixed));
            Equal(true, binary.SequenceEqual(ProgramCache.Read(warm.Key(mixed, mixed), out _)!));
            Equal(false, canonical == warm.Key(lf, different));
            Equal(false, canonical == warm.Key(joined, lf));
            Equal(true, warm.LegacyKey(lf, lf) == null);
            Equal(true, warm.LegacyKey(mixed, lf) is { } legacy && legacy != canonical);

            File.Copy(key, other);
            Equal(true, ProgramCache.Read(other, out _) == null);
            var damaged = File.ReadAllBytes(key);
            damaged[^1] = changed;
            File.WriteAllBytes(key, damaged);
            Equal(true, ProgramCache.Read(key, out _) == null);
            File.WriteAllBytes(key, binary);
            Equal(true, ProgramCache.Read(key, out _) == null);
            cache.Write(key, format, binary);
            Equal(true, binary.SequenceEqual(ProgramCache.Read(key, out _)!));
            var blocked = new ProgramCache(key, driver);
            blocked.Write(blocked.Key(vertex, pixel), format, binary);
            Equal(true, ProgramCache.Read(blocked.Key(vertex, pixel), out _) == null);
        }
        finally { work.Delete(true); }
    }

    internal static void Gx2PipelineCache()
    {
        const string name = "test.vkcache";
        const uint driver = 123, newer = 124;
        const byte first = 10, last = 50, changed = 42;
        byte[] data = [first, last];
        var work = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(work.FullName, name);
            Equal(true, ProgramCache.ReadPipelines(path, driver) == null);
            Equal(true, ProgramCache.Store(path, driver, data));
            Equal(true, data.SequenceEqual(ProgramCache.ReadPipelines(path, driver)!));
            Equal(true, ProgramCache.ReadPipelines(path, newer) == null);
            var damaged = File.ReadAllBytes(path);
            damaged[^1] = changed;
            File.WriteAllBytes(path, damaged);
            Equal(true, ProgramCache.ReadPipelines(path, driver) == null);
            File.WriteAllBytes(path, data);
            Equal(true, ProgramCache.ReadPipelines(path, driver) == null);
            const int padding = 1024;
            using (var file = File.OpenWrite(path))
                file.SetLength(ProgramCache.PIPELINE_LIMIT + padding);

            Equal(true, ProgramCache.ReadPipelines(path, driver) == null);
            Equal(true, ProgramCache.Store(path, newer, data));
            Equal(true, data.SequenceEqual(ProgramCache.ReadPipelines(path, newer)!));
        }
        finally { work.Delete(true); }
    }

    internal static void Gx2WarmQueue()
    {
        const int game = 512, title = 160, extra = 1, first = 0;
        const byte sentinel = 1;
        const uint format = 123;
        const string driver = "gl", vertex = "vertex";
        var work = Directory.CreateTempSubdirectory();
        try
        {
            var cache = new ProgramCache(work.FullName, driver);
            Enumerable.Range(first, game + extra).ToList().ForEach(i =>
                cache.Write(cache.Key(vertex, i.ToString()), format, [sentinel]));
            var oldest = cache.Key(vertex, first.ToString());
            var newest = cache.Key(vertex, game.ToString());
            File.SetLastWriteTimeUtc(oldest, DateTime.UnixEpoch);
            File.SetLastWriteTimeUtc(newest, DateTime.UtcNow.AddDays(extra));
            const int keys = 64, frames = 30;
            const string history = "startup.keys";
            var path = Path.Combine(Path.GetDirectoryName(oldest)!, history);
            var training = new ProgramCache(work.FullName, driver, fullGame: true);
            Equal(newest, training.Pending.Peek());
            Enumerable.Range(first, keys - extra).ToList().ForEach(i => training.RecordUse(cache.Key(vertex, i.ToString())));
            training.RecordUse(oldest);
            Enumerable.Range(first, frames).ToList().ForEach(_ => training.FinishStartup());
            Equal(false, File.Exists(path));
            training.RecordUse(cache.Key(vertex, (keys - extra).ToString()));
            Enumerable.Range(first, frames - extra).ToList().ForEach(_ => training.FinishStartup());
            Equal(false, File.Exists(path));
            training.FinishStartup();
            var preview = new ProgramCache(work.FullName, driver).Pending;
            Equal(title, preview.Count);
            Equal(newest, preview.Peek());
            var full = new ProgramCache(work.FullName, driver, fullGame: true).Pending;
            Equal(game, full.Distinct().Count());
            Equal(oldest, full.Peek());
            Equal(true, full.Contains(newest));
            Equal(newest, full.ElementAt(keys));
            File.WriteAllBytes(path, [sentinel]);
            Equal(newest, new ProgramCache(work.FullName, driver, fullGame: true).Pending.Peek());
        }
        finally { work.Delete(true); }
    }

    internal static void Validate()
    {
        var pica = _Pica();
        var gx2 = ShaderDecompiler.Translate(_Gx2());
        _Compile(Ctr.LcdShaders.VERTEX, Ctr.LcdShaders.FRAGMENT, _CompileTransfer);
        _Compile(pica.Vs, pica.Ps);
        _Compile(gx2.Vs, gx2.Ps);
        Array.ForEach(_Draws(), pair => _Compile(pair.Vs, pair.Ps));
        Array.ForEach(new[] { _TextureShader(false), _TextureShader(true) }, pair => _Compile(pair.Vs, pair.Ps));
        Array.ForEach(new[] { _LightShader(false), _LightShader(true) }, pair => _Compile(pair.Vs, pair.Ps));
    }

    private static void _Compile(string vertex, string fragment, Action<DirectoryInfo>? onCompiled = null)
    {
        var work = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(work.FullName, VERTEX), vertex);
            File.WriteAllText(Path.Combine(work.FullName, FRAGMENT), fragment);
            _Run(work, GLSLANG, LINK, VERTEX, FRAGMENT);
            _Run(work, GLSLANG, VULKAN, LINK, VERTEX, FRAGMENT);
            _Run(work, VALIDATOR, TARGET, VULKAN_ENV, VERTEX_MODULE);
            _Run(work, VALIDATOR, TARGET, VULKAN_ENV, FRAGMENT_MODULE);
            onCompiled?.Invoke(work);
        }
        finally { work.Delete(true); }
    }

    private static void _Run(DirectoryInfo work, string tool, params string[] args)
    {
        var start = new ProcessStartInfo(tool) { WorkingDirectory = work.FullName, UseShellExecute = false };
        Array.ForEach(args, start.ArgumentList.Add);
        using var process = Process.Start(start) ?? throw new InvalidOperationException(tool);
        process.WaitForExit();
        const int success = 0;
        Equal(success, process.ExitCode, tool);
    }
}
