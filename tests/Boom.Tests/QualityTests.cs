using Boom.Wiiu.Gpu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class QualityTests
{
    internal static void RenderTargets()
    {
        const uint tvWidth = 1280, tvHeight = 720, padWidth = 854, padHeight = 480, shadowEdge = 256;
        const uint color = 0x1A, shadow = 0x80E, depth = 0x11, flat = 1, cube = 3;
        const int native = 1, twice = 2;
        void CheckScales(RenderQuality quality)
        {
            Equal(quality.Television, quality.Scale(tvWidth, tvHeight, color, false, flat));
            Equal(quality.Television, quality.Scale(tvWidth, tvHeight, depth, true, flat));
            Equal(quality.Shadows, quality.Scale(shadowEdge, shadowEdge, shadow, false, flat));
            Equal(quality.Shadows, quality.Scale(shadowEdge, shadowEdge, depth, true, flat));
            Equal(native, quality.Scale(padWidth, padHeight, color, false, flat));
            Equal(native, quality.Scale(shadowEdge, shadowEdge, color, false, flat));
            Equal(native, quality.Scale(shadowEdge, shadowEdge, shadow, false, cube));
            Equal(native, quality.Scale(shadowEdge, shadowEdge, shadow, false, flat, copy: true));
        }

        CheckScales(new(native, native));
        CheckScales(new(native, twice));
        CheckScales(new(twice, native));
        CheckScales(new(twice, twice));
        const uint address = 0x1000;
        var key = new SurfaceKey(address, tvWidth, tvHeight, flat, color, flat, false, native);
        var scaled = key with { Scale = twice };
        Equal(false, key == scaled);
        var writers = new SurfaceWriters<object>();
        var target = new object();
        writers.Publish(scaled, target);
        Equal(target, writers.Find(key.Address, tvWidth, tvHeight));
        ShaderTests.ScaledCoordinates();
    }
}

internal static partial class ShaderTests
{
    internal static void ScaledCoordinates()
    {
        const int coordinateInput = 2;
        const uint enabled = 0x100;
        const string native = "floatBitsToInt(gl_FragCoord)", scaled = "gl_FragCoord * vec4(0.5, 0.5, 1.0, 1.0)";
        var pair = _Gx2();
        pair.PsRegs[coordinateInput] = enabled;
        Equal(true, ShaderDecompiler.Translate(pair).Ps.Contains(native));
        pair.DoublePixels = true;
        Equal(true, ShaderDecompiler.Translate(pair).Ps.Contains(scaled));
    }
}
