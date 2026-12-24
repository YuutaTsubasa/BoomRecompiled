using System.Numerics;
using Boom.Remake.Assets;

namespace Boom.Remake.Display;

internal sealed partial class OfflineScene
{
    private static Vector4 _Sample(SurfaceMap map, Vector2 uv)
    {
        var x = (uv.X - MathF.Floor(uv.X)) * map.Width - HALF;
        var y = (uv.Y - MathF.Floor(uv.Y)) * map.Height - HALF;
        var u = (int)MathF.Floor(x);
        var v = (int)MathF.Floor(y);
        Vector4 Color(int a, int b)
        {
            var col = a < default(int) ? map.Width - ONE : a >= map.Width ? default : a;
            var row = b < default(int) ? map.Height - ONE : b >= map.Height ? default : b;
            var i = FOUR * (col + row * map.Width);
            return new(map.Rgba[i], map.Rgba[i + ONE], map.Rgba[i + TWO], map.Rgba[i + THREE]);
        }
        return Vector4.Lerp(Vector4.Lerp(Color(u, v), Color(u + ONE, v), x - u),
            Vector4.Lerp(Color(u, v + ONE), Color(u + ONE, v + ONE), x - u), y - v) / byte.MaxValue;
    }

    private void _Plot(int pixel, float z, Vector4 color, Pass pass)
    {
        if (pass == Pass.Cutout && color.W < HALF || pass == Pass.Solid && color.W < FULL
            || pass == Pass.Blend && color.W >= FULL)
            return;
        if (pass == Pass.Blend)
            _pixels[pixel] = _Blend(_pixels[pixel], color);
        else if (pass is Pass.Add or Pass.Marker)
            _pixels[pixel] = Vector4.Min(Vector4.One, _pixels[pixel] + color.W * color);
        else
        {
            _pixels[pixel] = color;
            _z[pixel] = z;
        }
    }

    private Vector4 _Blend(Vector4 destination, Vector4 source)
    {
        if (!_transparent)
            return Vector4.Lerp(destination, source, source.W);

        var background = destination.W * (ONE - source.W);
        var opacity = source.W + background;
        return opacity > default(float)
            ? ((source * source.W + destination * background) / opacity) with { W = opacity }
            : Vector4.Zero;
    }
}
