using System.Numerics;
using Boom.Titles.Collections;

namespace Boom.Titles.Display;

internal sealed partial class OfflineScene
{
    private readonly struct TrianglePixels(OfflineScene scene, Draw draw, Vertex a, Vertex b, Vertex c,
        Vector2 p, Vector2 q, Vector2 r, int left, int top, int width, Vector3 scale, Vector3 clipZ) : IPixelVisitor
    {
        public void Visit(int i)
        {
            var x = i % width + left;
            var y = i / width + top;
            var point = new Vector2(x + HALF, y + HALF);
            var v = new Vector3(_Edge(r - q, point - q), _Edge(p - r, point - r), _Edge(q - p, point - p));
            if (!_Inside(v.X, r - q) || !_Inside(v.Y, p - r) || !_Inside(v.Z, q - p))
                return;

            var pixel = y * scene._width + x;
            v *= scale;
            var z = Vector3.Dot(v, clipZ);
            if (z > UNIT)
                return;

            if (z >= scene._z[pixel]) return;

            v /= v.X + v.Y + v.Z;
            scene._Shade(draw, a, b, c, pixel, z, v);
        }
    }

    private const int FIRST_VERTEX = 0, SECOND_VERTEX = 1, THIRD_VERTEX = 2;
    private const float NEAR_PLANE = 0, ZERO_AREA = 0, EDGE_ORIGIN = 0;
    private static float _Near(Vertex v) => v.Clip.W + v.Clip.Z;

    private static Vertex _Split(Vertex a, Vertex b)
    {
        var t = _Near(a) / (_Near(a) - _Near(b));
        return new(Vector4.Lerp(a.Clip, b.Clip, t), Vector4.Lerp(a.Tint, b.Tint, t),
            Vector2.Lerp(a.UV, b.UV, t));
    }

    private void _Draw(Draw draw) => Sequence.Range(draw.Indices.Length / TRIANGLE_SIZE, i =>
    {
        Vertex At(int j) => draw.Vertices[draw.Indices[i * TRIANGLE_SIZE + j]];
        var a = At(FIRST_VERTEX);
        var b = At(SECOND_VERTEX);
        var c = At(THIRD_VERTEX);
        var x = _Near(a) >= NEAR_PLANE;
        var y = _Near(b) >= NEAR_PLANE;
        var z = _Near(c) >= NEAR_PLANE;
        if (x && y && z)
        {
            _Triangle(draw, a, b, c);
            return;
        }

        if (!x && !y && !z)
            return;

        if (x == y)
            (a, b, c, x) = (c, a, b, z);
        else if (x == z)
            (a, b, c, x) = (b, c, a, y);
        var ab = _Split(a, b);
        var ac = _Split(a, c);
        if (x)
        {
            _Triangle(draw, a, ab, ac);
            return;
        }

        _Triangle(draw, ab, b, c);
        _Triangle(draw, ab, c, ac);
    });

    private Vector2 _Screen(Vector4 p) => new((UNIT + p.X / p.W) * _width * HALF, (UNIT - p.Y / p.W) * _height * HALF);
    private static float _Edge(Vector2 d, Vector2 p) => d.X * p.Y - d.Y * p.X;
    private static bool _Inside(float weight, Vector2 edge) => weight > EDGE_ORIGIN
        || weight == EDGE_ORIGIN && (edge.Y < EDGE_ORIGIN || edge.Y == EDGE_ORIGIN && edge.X > EDGE_ORIGIN);

    private void _Triangle(Draw draw, Vertex a, Vertex b, Vertex c)
    {
        var p = _Screen(a.Clip);
        var q = _Screen(b.Clip);
        var r = _Screen(c.Clip);
        var min = Vector2.Max(Vector2.Zero, Vector2.Min(p, Vector2.Min(q, r)));
        var max = Vector2.Min(new(_width, _height), Vector2.Max(p, Vector2.Max(q, r)));
        var area = _Edge(q - p, r - p);
        if (!float.IsFinite(area) || area == ZERO_AREA || min.X >= max.X || min.Y >= max.Y)
            return;

        if (area < ZERO_AREA)
            (b, c, q, r, area) = (c, b, r, q, -area);
        var left = (int)min.X;
        var top = (int)min.Y;
        var width = (int)MathF.Ceiling(max.X) - left;
        var height = (int)MathF.Ceiling(max.Y) - top;
        var scale = Vector3.One / new Vector3(a.Clip.W, b.Clip.W, c.Clip.W) / area;
        var clipZ = new Vector3(a.Clip.Z, b.Clip.Z, c.Clip.Z);
        var pixels = new TrianglePixels(this, draw, a, b, c, p, q, r, left, top, width, scale, clipZ);
        PixelTraversal.Apply(ref pixels, FIRST_PIXEL, width * height);
    }

    private void _Shade(Draw draw, Vertex a, Vertex b, Vertex c, int pixel, float z, Vector3 v)
    {
        if (_recordUv != null)
        {
            if (draw.Pass is Pass.Add or Pass.Blend)
                _recordUv(pixel, v.X * a.UV + v.Y * b.UV + v.Z * c.UV);
            return;
        }

        var color = v.X * a.Tint + v.Y * b.Tint + v.Z * c.Tint;
        if (draw.Texture is {} texture)
            color *= _Sample(texture, v.X * a.UV + v.Y * b.UV + v.Z * c.UV);
        _Plot(pixel, z, color, draw.Pass);
    }
}
