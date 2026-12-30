using System.Numerics;

namespace Boom.Ctr;

internal static partial class ScreenComposition
{
    private ref struct CaptionBounds(ReadOnlySpan<float> vertices, int stride, Vector4 horizontal, Vector4 divisor) : IPixelVisitor
    {
        private readonly ReadOnlySpan<float> _vertices = vertices;
        private float _left = float.PositiveInfinity, _right = float.NegativeInfinity;

        public void Visit(int index)
        {
            var position = new Vector4(_vertices[(index * stride)..]);
            var x = Vector4.Dot(horizontal, position) / Vector4.Dot(divisor, position);
            _left = MathF.Min(_left, x);
            _right = MathF.Max(_right, x);
        }

        internal readonly bool Centered => _left > -UNIT && _right < UNIT && _left < EMPTY && _right > EMPTY
            && MathF.Abs((_left + _right) * HALF) < CENTER_LIMIT;
    }

    private const int GLYPH_VERTICES = 6, CLIP_Y = 4, CLIP_W = 12;
    private const float CENTER_LIMIT = 1f / 3f;

    internal static bool CenteredCaption(ReadOnlySpan<float> uniforms, ReadOnlySpan<float> vertices, int stride, int count)
    {
        if (count % GLYPH_VERTICES != 0) return false;

        var bounds = new CaptionBounds(vertices, stride, new Vector4(uniforms[CLIP_Y..]), new Vector4(uniforms[CLIP_W..]));
        PixelTraversal.Apply(ref bounds, EMPTY, count);
        return bounds.Centered;
    }
}
