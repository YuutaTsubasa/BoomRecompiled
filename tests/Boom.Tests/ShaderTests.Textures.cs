using Boom.Ctr.Gpu;
using Boom.Graphics;

namespace Boom.Tests;

internal static partial class ShaderTests
{
    private static readonly byte[] TEXTURE_MAGIC = "PIC2"u8.ToArray();

    internal static void Gx2CubeLevels()
    {
        const uint macro = 4, micro = 2, bits = 128, edge = 512, smallEdge = 128;
        const uint first = 1, third = 3, last = 5, largePitch = 64, smallPitch = 16, paddedPitch = 8;
        const ulong firstBytes = 393216, thirdBytes = 24576, paddedBytes = 6144;
        var large = Wiiu.Gpu.AddrLib.CubeLevel(macro, bits, edge, first, true);
        Check.Equal(macro, large.TileMode);
        Check.Equal(largePitch, large.Pitch);
        Check.Equal(firstBytes, large.Size);
        var small = Wiiu.Gpu.AddrLib.CubeLevel(macro, bits, edge, third, true);
        Check.Equal(micro, small.TileMode);
        Check.Equal(smallPitch, small.Pitch);
        Check.Equal(thirdBytes, small.Size);
        Check.Equal(small, Wiiu.Gpu.AddrLib.CubeLevel(macro, bits, smallEdge, first, true));
        var tail = Wiiu.Gpu.AddrLib.CubeLevel(macro, bits, smallEdge, last, true);
        Check.Equal(paddedPitch, tail.Pitch);
        Check.Equal(paddedBytes, tail.Size);
    }

    internal static void Gx2CubeFace()
    {
        const int faceBytes = 1024, faces = 6, invalidFace = 6, face = 4, padding = 29, blockBytes = 16;
        const uint sourcePitch = 1, pitch = 8, edge = 4, bits = 128, tile = 2, swizzle = 0, oversized = 16384;
        const int total = faces * faceBytes, missing = 1;
        var storage = new byte[total + padding + padding];
        var expected = new byte[storage.Length];
        var source = new byte[blockBytes];
        const byte marker = 0xAB;
        Array.Fill(source, marker);
        var target = storage.AsSpan(padding, total);
        Check.Equal(false, Wiiu.Gpu.CubeFace.Copy(source, sourcePitch, target, pitch, edge, bits, tile, swizzle, invalidFace));
        Check.Equal(false, Wiiu.Gpu.CubeFace.Copy(source.AsSpan(missing), sourcePitch, target, pitch, edge, bits, tile, swizzle, face));
        Check.Equal(false, Wiiu.Gpu.CubeFace.Copy(source, sourcePitch, target[missing..], pitch, edge, bits, tile, swizzle, face));
        Check.Equal(false, Wiiu.Gpu.CubeFace.Copy(source, pitch, target, pitch, edge, bits, tile, swizzle, face));
        Check.Equal(false, Wiiu.Gpu.CubeFace.Copy(source, sourcePitch, target, sourcePitch, edge, bits, tile, swizzle, face));
        Check.Equal(false, Wiiu.Gpu.CubeFace.Copy(source, sourcePitch, target, pitch, oversized, bits, tile, swizzle, face));
        Check.Equal(true, storage.AsSpan().SequenceEqual(expected));
        Check.Equal(true, Wiiu.Gpu.CubeFace.Copy(source, sourcePitch, target, pitch, edge, bits, tile, swizzle, face));
        source.CopyTo(expected, padding + faceBytes * face);
        Check.Equal(true, storage.AsSpan().SequenceEqual(expected));
    }

    internal static void TextureBindings() => _CheckPayload(TEXTURE_MAGIC, null);

    private static void _CheckPayload(byte[] magic, ReplayLighting? lighting)
    {
        const int floatBytes = sizeof(float);
        const int side = 1, start = 0, vertices = 3, stride = 64, uniforms = 408, fragment = 36;
        const uint triangles = 4, unused = 0, color = 0xFF204060;
        var draw = new PicaReplay(side, side, side, side, triangles, vertices, unused);
        var textures = _Textures(!lighting.HasValue);
        using var stream = new MemoryStream();
        draw.WriteTextures(stream, new float[vertices * stride], null, start, new float[uniforms], new float[fragment], textures, _Bytes([color]), lighting);
        stream.Position = start;
        using var reader = new BinaryReader(stream);
        Check.Equal(true, reader.ReadBytes(magic.Length).SequenceEqual(magic));
        int[] header = [side, side, textures.Length, start, (int)triangles, vertices, start];
        Array.ForEach(header, value => Check.Equal(value, reader.ReadInt32()));
        stream.Position += (vertices * stride + uniforms + fragment) * floatBytes;
        Array.ForEach(textures, texture =>
        {
            Check.Equal(texture.Unit, reader.ReadInt32());
            Check.Equal(texture.Width, reader.ReadInt32());
            Check.Equal(texture.Height, reader.ReadInt32());
            Check.Equal(texture.Parameters, reader.ReadUInt32());
            Check.Equal(texture.Border, reader.ReadUInt32());
            Check.Equal(true, texture.Pixels.SequenceEqual(reader.ReadBytes(texture.Pixels.Length)));
        });
        if (lighting is { } light)
        {
            Array.ForEach(light.Uniforms, value => Check.Equal(value, reader.ReadSingle()));
            Array.ForEach(light.Lookup, value => Check.Equal(value, reader.ReadSingle()));
        }

        Check.Equal(color, reader.ReadUInt32());
        Check.Equal(stream.Length, stream.Position);
    }

    private static Draw _TextureShader(bool sparse)
    {
        const string name = "textures";
        const uint position = 0x4C000000, uv01 = 0x4C201000, uv2 = 0x4C402000, end = 0x88000000, identity = 0x36F;
        const int registers = 0x300, config = 0x80, lightingOff = 0x1C6, entry = 0, mode = 2, penultimate = 4;
        const uint disabled = 1, all = 7, shared = 0x2005, add = 2, firstTwo = 0x30043, previousAndThird = 0x3005F;
        const byte x = 0, y = 1, z = 2, w = 3, u0 = 12, v0 = 13, u1 = 14, v1 = 15, u2 = 22, v2 = 23;
        var state = new uint[registers];
        state[config] = sparse ? shared : all;
        state[lightingOff] = disabled;
        var stages = PicaFragment.STAGE_BASE;
        state[stages[penultimate]] = firstTwo;
        state[stages[penultimate] + mode] = add;
        state[stages.Last()] = previousAndThird;
        state[stages.Last() + mode] = add;
        var vs = PicaShader.Translate([position, uv01, uv2, end], [identity], entry, [x, y, z, w, u0, v0, u1, v1, u2, v2]);
        return new(name, vs, PicaFragment.Generate(state));
    }

    private static ReplayTexture[] _Textures(bool sparse)
    {
        const int a = 0, b = 1, c = 2, single = 1, texels = 2;
        const uint repeatU = 0x2000, repeatMinLinear = 0x2004, magLinear = 2, mirrorU = 0x3000, borderV = 0x100, clear = 0, white = uint.MaxValue;
        const uint lowRed = 0xFF000020, highRed = 0xFF000080, lowGreen = 0xFF000000, highGreen = 0xFF008000;
        const uint lowBlue = 0xFF100000, highBlue = 0xFF700000;
        var red = new ReplayTexture(a, texels, single, sparse ? repeatMinLinear : repeatU, clear, _Bytes([lowRed, highRed]));
        var blue = _Bytes([lowBlue, highBlue]);
        if (sparse) return [new(c, single, texels, borderV, white, blue), red];

        return [red, new(b, single, texels, magLinear, clear, _Bytes([lowGreen, highGreen])), new(c, texels, single, mirrorU, clear, blue)];
    }

    private static uint _ExpectedTexturePixel(int x, int y, bool sparse)
    {
        const int band = 8, period = 16, first = 4, last = 12, middle = 8, greenStep = 16, half = 8, limit = 128;
        const uint lowRed = 0xFF000020, highRed = 0xFF000080, lowBlue = 0x100000, highBlue = 0x700000;
        const int greenShift = 8, minimum = 0;
        const int minPeriod = 4, minBand = 2;
        const uint quarterRange = 24;
        if (sparse && (y < first || y >= last)) return uint.MaxValue;

        if (sparse)
        {
            var filtered = x % minPeriod < minBand ? lowRed + quarterRange : highRed - quarterRange;
            return filtered + (y < middle ? lowBlue : highBlue);
        }

        var red = x % period < band ? lowRed : highRed;
        var green = Math.Clamp(y * greenStep + half - first * greenStep, minimum, limit);
        return red + BitHelper.ShiftLeft((uint)green, greenShift) + (x < period ? highBlue : lowBlue);
    }

    private static void _MultiTexture(DirectoryInfo work, string path, PicaReplay draw, float[] vertices, float[] vs, float[] fs)
    {
        const string pair = "pair", folder = "textures";
        const int stride = 64, first = 7, start = 0, u = 4, v = 5;
        const float repeat = 2, minify = 24, offset = 1, half = 0.5f;
        const uint all = 15, unused = 0, seed = 0xFF010203;
        var directory = work.CreateSubdirectory(folder);
        var box = new RasterBox(start, start, draw.Width, draw.Height);
        var raster = new PicaRaster(box, box, all, false, unused, unused);
        var size = draw.Width * draw.Height;
        void Save(DirectoryInfo target, bool sparse)
        {
            var shader = _TextureShader(sparse);
            _Compile(shader.Vs, shader.Ps, modules =>
            {
                File.Copy(Path.Combine(modules.FullName, VERTEX_MODULE), Path.Combine(target.FullName, VERTEX_MODULE));
                File.Copy(Path.Combine(modules.FullName, FRAGMENT_MODULE), Path.Combine(target.FullName, FRAGMENT_MODULE));
            });
            Array.ForEach(Enumerable.Range(start, CORNERS.Length).ToArray(), i =>
            {
                var s = CORNERS[i][u];
                var t = CORNERS[i][v];
                var scale = sparse ? minify : repeat;
                float[] uv = [scale * s, t, s, sparse ? repeat * t - half : t, offset + s, t];
                uv.CopyTo(vertices, i * stride + u);
            });
            var pixels = Enumerable.Range(start, size).Select(i => _ExpectedTexturePixel(i % draw.Width, i / draw.Width, sparse)).ToArray();
            using var output = File.Open(Path.Combine(target.FullName, PicaReplay.FILE_NAME), FileMode.CreateNew);
            draw.WriteTextures(output, vertices, STRIP_INDICES, first, vs, fs, _Textures(sparse), _Bytes(pixels));
        }

        Save(directory, false);
        Save(directory.CreateSubdirectory(PicaRaster.SECOND), true);
        raster.SavePair(directory.FullName, raster, _Bytes(Enumerable.Repeat(seed, size).ToArray()));
        _Run(directory, path, pair);
    }
}
