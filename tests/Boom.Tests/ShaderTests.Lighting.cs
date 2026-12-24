using Boom.Ctr.Gpu;
using Boom.Graphics;

namespace Boom.Tests;

internal static partial class ShaderTests
{
    private static readonly byte[] LIGHT_MAGIC = "PIC3"u8.ToArray();

    private static Draw _LightShader(bool signed)
    {
        const string name = "lighting";
        const uint position = 0x4C000000, uv = 0x4C201000, view = 0x4C402000, end = 0x88000000, identity = 0x36F;
        const byte x = 0, y = 1, z = 2, w = 3, u = 12, v = 13, skip = 31, vx = 18, vy = 19, vz = 20, quatW = 7;
        const int registers = 0x300, config = 0x80, flags = 0x149, disable = 0x1C4, absolute = 0x1D0, input = 0x1D1;
        const int entry = 0, mode = 2, penultimate = 4;
        const uint texture = 1, directionalTwoSided = 3, disableSpotDistanceReflection = 0x01100100;
        const uint signedInput = 2, unsignedInput = 0, lightNormal = 3, sumLights = 0x10021, multiplyTexture = 0x3003F;
        const uint add = 2, product = 1;
        var state = new uint[registers];
        state[config] = texture;
        state[flags] = directionalTwoSided;
        state[disable] = disableSpotDistanceReflection;
        state[absolute] = signed ? signedInput : unsignedInput;
        state[input] = lightNormal;
        var stages = PicaFragment.STAGE_BASE;
        state[stages[penultimate]] = sumLights;
        state[stages[penultimate] + mode] = add;
        state[stages.Last()] = multiplyTexture;
        state[stages.Last() + mode] = product;
        var vs = PicaShader.Translate([position, uv, view, end], [identity], entry, [x, y, z, w, u, v, skip, skip, vx, vy, vz, quatW]);
        return new(name, vs, PicaFragment.Generate(state));
    }

    private static ReplayLighting _LightData(bool signed)
    {
        const int specularRed = 0, diffuseGreen = 9, directionY = 17, directionZ = 18, ambientBlue = 226;
        const int unsignedIndex = 153, signedIndex = 179, channels = 2;
        const float red = 160, green = 100, blue = 32, channelMax = 255, y = 4, z = -3;
        const float low = 0.25f, high = 0.75f, slope = 0.3125f;
        var data = new float[PicaLighting.DATA.Length];
        data[specularRed] = red / channelMax;
        data[diffuseGreen] = green / channelMax;
        data[directionY] = y;
        data[directionZ] = z;
        data[ambientBlue] = blue / channelMax;
        var lut = new float[PicaLighting.LUT.Length];
        var offset = (signed ? signedIndex : unsignedIndex) * channels;
        lut[offset] = signed ? high : low;
        lut[offset + 1] = signed ? -slope : slope;
        return new(data, lut);
    }

    internal static void LightingPayload()
    {
        const int vectors = 57, components = 4, rows = 24, entries = 256, channels = 2;
        const string unsignedCall = "LutU(0,", signedCall = "LutS(0,";
        var light = _LightData(true);
        Check.Equal(vectors * components, light.Uniforms.Length);
        Check.Equal(rows * entries * channels, light.Lookup.Length);
        _CheckPayload(LIGHT_MAGIC, light);
        Check.Equal(true, _LightShader(false).Ps.Contains(unsignedCall));
        Check.Equal(true, _LightShader(true).Ps.Contains(signedCall));
    }

    internal static void ReplayContinuity()
    {
        const uint color = 0xFF103050, other = 0xFF103051;
        const uint packed = 0x123456AB, depthChange = 0x123457AB, stencilChange = 0x123456AA;
        var target = new ReplayTarget(_Bytes([color, other]), [packed, packed]);
        Check.Equal(true, target.Matches(_Bytes([color, other]), [packed, packed]));
        Check.Equal(false, target.Matches(_Bytes([other, color]), [packed, packed]));
        Check.Equal(false, target.Matches(_Bytes([color, other]), [packed, depthChange]));
        Check.Equal(false, target.Matches(_Bytes([color, other]), [stencilChange, packed]));
        Check.Equal(false, target.Matches(_Bytes([color]), [packed]));
    }

    private static void _Lighting(DirectoryInfo work, string path, PicaReplay draw, float[] vertices, float[] vs, float[] fs)
    {
        const string transition = "transition", folder = "lighting";
        const int middle = 1, last = 2;
        const uint lessWrite = 0x1041, equalRead = 0x21, far = 0xFFFFFF00;
        const int first = 7, start = 0, stride = 64, viewX = 8, quaternionW = 11, unit = 0, size = 2;
        const uint mask = 15, unused = 0, white = uint.MaxValue, black = 0xFF000000;
        const uint unsignedColor = 0xFF203C46, signedColor = 0xFF203C6E;
        const float axis = 1;
        var directory = work.CreateSubdirectory(folder);
        var box = new RasterBox(start, start, draw.Width, draw.Height);
        var raster = new PicaRaster(box, box, mask, false, unused, unused);
        var pixels = draw.Width * draw.Height;
        var texture = new ReplayTexture(unit, size, size, unused, unused, _Bytes([white, black, black, white]));
        var input = vertices.ToArray();
        Array.ForEach(Enumerable.Range(start, CORNERS.Length).ToArray(), i =>
        {
            input[i * stride + viewX] = axis;
            input[i * stride + quaternionW] = axis;
        });
        void Save(DirectoryInfo target, bool signed)
        {
            var shader = _LightShader(signed);
            _Compile(shader.Vs, shader.Ps, modules =>
            {
                File.Copy(Path.Combine(modules.FullName, VERTEX_MODULE), Path.Combine(target.FullName, VERTEX_MODULE));
                File.Copy(Path.Combine(modules.FullName, FRAGMENT_MODULE), Path.Combine(target.FullName, FRAGMENT_MODULE));
            });
            var lit = signed ? signedColor : unsignedColor;
            var reference = Enumerable.Range(start, pixels).Select(i =>
                (i % draw.Width < draw.Width / size) == (i / draw.Width < draw.Height / size) ? lit : black).ToArray();
            using var output = File.Open(Path.Combine(target.FullName, PicaReplay.FILE_NAME), FileMode.CreateNew);
            draw.WriteTextures(output, input, STRIP_INDICES, first, vs, fs, [texture], _Bytes(reference), _LightData(signed));
        }

        Save(directory.CreateSubdirectory(PicaStep.Folder(start)), false);
        var unlit = directory.CreateSubdirectory(PicaStep.Folder(middle));
        File.Copy(Path.Combine(work.FullName, VERTEX_MODULE), Path.Combine(unlit.FullName, VERTEX_MODULE));
        File.Copy(Path.Combine(work.FullName, FRAGMENT_MODULE), Path.Combine(unlit.FullName, FRAGMENT_MODULE));
        var flat = texture with { Pixels = _Bytes([white, white, white, white]) };
        using (var file = File.Open(Path.Combine(unlit.FullName, PicaReplay.FILE_NAME), FileMode.CreateNew))
            draw.WriteTextures(file, vertices, STRIP_INDICES, first, vs, fs, [flat], _Bytes(Enumerable.Repeat(white, pixels).ToArray()));

        Save(directory.CreateSubdirectory(PicaStep.Folder(last)), true);
        var written = new uint[pixels];
        var write = new PicaStep(raster, new(lessWrite, unused, unused, unused), written);
        var read = new PicaStep(raster, new(equalRead, unused, unused, unused), written);
        PicaStep.Save(directory.FullName, _Bytes(Enumerable.Repeat(black, pixels).ToArray()),
            Enumerable.Repeat(far, pixels).ToArray(), [write, read, read], lightStart: true);
        _Run(directory, path, transition);
    }
}
