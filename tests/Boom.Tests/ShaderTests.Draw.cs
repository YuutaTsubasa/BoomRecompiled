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
            if (args[index] == vulkan && name == pica)
            {
                _Replay(work, path);
                _LcdReadback(path);
            }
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
        _Pair(work, path, draw, vertices, vs, fs);
        _Depth(work, path, draw, vertices, vs, fs);
        _Lighting(work, path, draw, vertices, vs, fs);
        _MultiTexture(work, path, draw, vertices, vs, fs);
    }

    private static void _Pair(DirectoryInfo work, string path, Graphics.PicaReplay draw, float[] vertices, float[] vs, float[] fs)
    {
        const string pair = "pair";
        const int start = 0, firstIndex = 7, offset = 3, shift = -2, left = 3, top = 2, span = 24, rows = 12;
        const int rightLeft = 11, rightTop = 4, rightSpan = 20, rightRows = 8;
        const uint seed = 0xE63C2814, opaque = 0xFF1050C8, translucent = 0x80F08C28, overSeed = 0x8096281E, overOpaque = 0x80805078;
        const uint all = 15, preserveGreen = 13, sourceOver = 0x01760000, unused = 0;
        var directory = work.CreateSubdirectory(pair);
        var second = directory.CreateSubdirectory(Graphics.PicaRaster.SECOND);
        var firstClip = new Graphics.RasterBox(left, top, span, rows);
        var nextClip = new Graphics.RasterBox(rightLeft, rightTop, rightSpan, rightRows);
        var a = new Graphics.PicaRaster(new(shift, offset, draw.Width, draw.Height), firstClip, all, false, unused, unused);
        var b = new Graphics.PicaRaster(new(offset, start, draw.Width, draw.Height), nextClip, preserveGreen, true, sourceOver, unused);
        var initial = Enumerable.Repeat(seed, draw.Width * draw.Height).ToArray();
        bool Inside(int i, Graphics.RasterBox clip) => i % draw.Width >= clip.X && i % draw.Width < clip.X + clip.Width &&
            i / draw.Width >= clip.Y && i / draw.Width < clip.Y + clip.Height;
        var first = initial.Select((pixel, i) => Inside(i, firstClip) && Inside(i, a.Viewport) ? opaque : pixel).ToArray();
        var result = first.Select((pixel, i) => !Inside(i, nextClip)
            ? pixel
            : pixel == opaque
                ? overOpaque
                : overSeed).ToArray();
        void Save(DirectoryInfo folder, uint color, uint[] reference)
        {
            File.Copy(Path.Combine(work.FullName, VERTEX_MODULE), Path.Combine(folder.FullName, VERTEX_MODULE));
            File.Copy(Path.Combine(work.FullName, FRAGMENT_MODULE), Path.Combine(folder.FullName, FRAGMENT_MODULE));
            var texture = Enumerable.Repeat(color, draw.TextureWidth * draw.TextureHeight).ToArray();
            draw.Save(folder.FullName, vertices, STRIP_INDICES, firstIndex, vs, fs, _Bytes(texture), _Bytes(reference));
        }

        Save(directory, opaque, first);
        Save(second, translucent, result);
        a.SavePair(directory.FullName, b, _Bytes(initial));
        _Run(directory, path, pair);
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
        const string position = "gl_Position =", sample = "sampleSurface(", discard = "discard";
        Array.ForEach(_Draws(), pair =>
        {
            Equal(true, pair.Vs.Contains(position), pair.Name);
            Equal(false, pair.Vs.Contains(sample), pair.Name);
            Equal(true, pair.Ps.IndexOf(sample, StringComparison.Ordinal) != pair.Ps.LastIndexOf(sample, StringComparison.Ordinal), pair.Name);
            Equal(true, pair.Ps.Contains(discard), pair.Name);
        });
    }
}
