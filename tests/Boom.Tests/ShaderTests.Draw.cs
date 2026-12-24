using Boom.Ctr.Gpu;
using Boom.Wiiu.Gpu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static partial class ShaderTests
{
    private readonly record struct Draw(string Name, string Vs, string Ps);

    internal static bool RunReadback(string[] args)
    {
        var runner = _Readback(args);
        if (runner == null) return false;

        Array.ForEach(_Draws(), pair => _Compile(pair.Vs, pair.Ps, work => runner(work, pair.Name)));
        return true;
    }

    private static Action<DirectoryInfo, string>? _Readback(string[] args)
    {
        const string vulkan = "--vulkan-readback", metal = "--metal-readback", pica = "pica";
        const int single = 1;
        int index = Array.FindIndex(args, arg => arg is vulkan or metal);
        if (index < 0) return null;

        if (args.Count(arg => arg is vulkan or metal) != single || index + 1 >= args.Length)
            throw new ArgumentException("Specify one readback option and its test executable.");

        var path = Path.GetFullPath(args[index + 1]);
        if (!File.Exists(path)) throw new FileNotFoundException("Build the readback executable first.", path);

        return (work, name) =>
        {
            if (args[index] == metal) _Metal(work);

            _Run(work, path, name);
            if (args[index] == vulkan && name == pica) _Replay(work, path);
        };
    }

    private static readonly uint[] TEXELS = [0xFF1223FA, 0xC034DE8A, 0x802FBD0A, 0x7F00FFFF];
    private static readonly int[] STRIP_INDICES = [7, 9, 8, 10];
    private static readonly float[][] CORNERS = [[-1,-1,0,1,0,0], [-1,1,0,1,0,1], [1,-1,0,1,1,0], [1,1,0,1,1,1]];

    private static void _Replay(DirectoryInfo work, string path)
    {
        const int stride = 64, width = 32, height = 16, size = 2, count = 4, first = 7, start = 0;
        const int vsSize = 408, fsSize = 36, aspect = 404, alphaRef = 28, threshold = 127;
        const uint strip = 5, nearest = 0, clear = 0;
        const float normal = 1;
        const string replay = "replay";
        float[] vertices = new float[stride * count], vs = new float[vsSize], fs = new float[fsSize];
        vs[aspect] = normal;
        fs[alphaRef] = threshold;
        Array.ForEach(Enumerable.Range(start, count).ToArray(), i => CORNERS[i].CopyTo(vertices, i * stride));
        var reference = Enumerable.Range(start, width * height).Select(i =>
        {
            var cell = i % width * size / width + i / width * size / height * size;
            return cell == TEXELS.Length - 1 ? clear : TEXELS[cell];
        }).ToArray();
        var draw = new Graphics.PicaReplay(width, height, size, size, strip, count, nearest);
        draw.Save(work.FullName, vertices, STRIP_INDICES, first, vs, fs, _Bytes(TEXELS), _Bytes(reference));
        _Run(work, path, replay);
    }

    private static byte[] _Bytes(uint[] rgba) => System.Runtime.InteropServices.MemoryMarshal.AsBytes(rgba.AsSpan()).ToArray();

    private static void _Metal(DirectoryInfo work)
    {
        const string tool = "spirv-cross", msl = "--msl", version = "--msl-version", target = "20100";
        const string flip = "--flip-vert-y", output = "--output", suffix = ".metal";
        _Run(work, tool, VERTEX_MODULE, msl, version, target, flip, output, VERTEX + suffix);
        _Run(work, tool, FRAGMENT_MODULE, msl, version, target, output, FRAGMENT + suffix);
    }

    private static Draw[] _Draws() => [_PicaDraw(), _Gx2Draw()];

    private static Draw _PicaDraw()
    {
        const string name = "pica";
        const uint movPosition = 0x4C000000, movUv = 0x4C201000, end = 0x88000000, identity = 0x36F;
        const int registers = 0x300, textures = 0x80, lightingOff = 0x1C6, alphaTest = 0x104, entry = 0;
        const uint enabled = 1, greater = 0x61, textureRgba = 0x30003;
        const byte x = 0, y = 1, z = 2, w = 3, u = 12, v = 13;
        byte[] outputs = [x, y, z, w, u, v];
        var state = new uint[registers];
        state[textures] = enabled;
        state[lightingOff] = enabled;
        state[alphaTest] = greater;
        state[PicaFragment.STAGE_BASE.Last()] = textureRgba;
        var vs = PicaShader.Translate([movPosition, movUv, end], [identity], entry, outputs);
        return new(name, vs, PicaFragment.Generate(state));
    }

    private static Draw _Gx2Draw()
    {
        const string name = "gx2";
        const int inputCountReg = 16, inputs = 2, secondSemantic = 18, paramExport = 4, sampleResult = 5, sampleSource = 6;
        const uint uvFromR2 = 0x14000, normalizedRgba = 0x300D1000, xy = 0x00800000;
        const uint perVertex = 0, uvLocation = 1, uvOffset = 16;
        var pair = _Gx2();
        var position = pair.Attribs.First() with { Type = perVertex, Divisor = perVertex };
        pair.Attribs = [position, position with { Location = uvLocation, Offset = uvOffset }];
        Array.Resize(ref pair.VsRegs, secondSemantic + 1);
        pair.VsRegs[inputCountReg] = inputs;
        pair.VsRegs[secondSemantic] = uvLocation;
        pair.VsCode[paramExport] = uvFromR2;
        pair.PsCode[sampleResult] = normalizedRgba;
        pair.PsCode[sampleSource] = xy;
        var (vs, ps, vi, pi) = ShaderDecompiler.Translate(pair);
        Equal(false, vi.Unsupported.Any());
        Equal(false, pi.Unsupported.Any());
        return new(name, vs, ps);
    }

    internal static void TexturedDraws()
    {
        const string position = "gl_Position =", sample = "texture(", discard = "discard";
        Array.ForEach(_Draws(), pair =>
        {
            Equal(true, pair.Vs.Contains(position), pair.Name);
            Equal(true, pair.Ps.Contains(sample), pair.Name);
            Equal(true, pair.Ps.Contains(discard), pair.Name);
        });
    }
}
