using System.Numerics;
using Boom.Titles.Assets;

namespace Boom.Titles.Display;

internal sealed partial class OfflineScene
{
    private const int MIN_COORDINATE = 0;
    private const int FIRST_PIXEL = 0;
    private const float TRANSPARENT = 0;
    private static Vector4 _Sample(SurfaceMap map, Vector2 uv)
    {
        var x = (uv.X - MathF.Floor(uv.X)) * map.Width - HALF;
        var y = (uv.Y - MathF.Floor(uv.Y)) * map.Height - HALF;
        var u = (int)MathF.Floor(x);
        var v = (int)MathF.Floor(y);
        Vector4 Color(int a, int b)
        {
            var col = a < MIN_COORDINATE
                ? map.Width - UNIT
                : a >= map.Width
                    ? FIRST_PIXEL
                    : a;
            var row = b < MIN_COORDINATE
                ? map.Height - UNIT
                : b >= map.Height
                    ? FIRST_PIXEL
                    : b;
            var i = RGBA_BYTES * (col + row * map.Width);
            return new(map.Rgba[i], map.Rgba[i + GREEN], map.Rgba[i + BLUE], map.Rgba[i + ALPHA]);
        }

        return Vector4.Lerp(Vector4.Lerp(Color(u, v), Color(u + UNIT, v), x - u),
            Vector4.Lerp(Color(u, v + UNIT), Color(u + UNIT, v + UNIT), x - u), y - v) / byte.MaxValue;
    }

    private void _Plot(int pixel, float z, Vector4 color, Pass pass)
    {
        if (pass == Pass.Cutout && color.W < HALF || pass == Pass.Solid && color.W < FULL
            || pass == Pass.Blend && color.W >= FULL)
            return;

        if (pass == Pass.Blend)
            _pixels[pixel] = _Blend(_pixels[pixel], color);
        else if (pass == Pass.Add)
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

        var background = destination.W * (UNIT - source.W);
        var opacity = source.W + background;
        return opacity > TRANSPARENT
            ? ((source * source.W + destination * background) / opacity) with { W = opacity }
            : Vector4.Zero;
    }
}
