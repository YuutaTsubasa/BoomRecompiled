using System.Numerics;
using Boom.Titles.Assets;
using Boom.Titles.Collections;
using SDL;

namespace Boom.Titles.Display;

internal sealed partial class OfflineScene
{
    private readonly record struct ScrollPixel(int Pixel, int Left, int Right, float Mix, float Y);
    private const int MIN_COLUMN = 0;
    private readonly Dictionary<SurfaceMap, Vector4[]> _scrollTextures = [];
    private Action<int, Vector2>? _recordUv;

    public Action<double>? VerticalScroll(CookedModels models, MeshPart part, Vector3[] world, SDL_Vertex[] colors, Vector3 center)
    {
        if (!models.Scrolls.TryGetValue(part.Material, out var scroll) || scroll.ScrollsHorizontally || colors.Length == FIRST_PIXEL
            || !models.Materials.TryGetValue(part.Material, out var id) || !models.Textures.TryGetValue(id, out var source))
            return null;

        var tint = colors.First().color;
        var additive = models.Additive.Contains(part.Material);
        if (!models.AlphaBlend.Contains(part.Material) || !additive && tint.a >= FULL ||
            colors.Any(v => v.color.r != tint.r || v.color.g != tint.g || v.color.b != tint.b || v.color.a != tint.a))
            return null;

        var texture = source.Value;
        if (!_scrollTextures.TryGetValue(texture, out var texels))
        {
            texels = new Vector4[texture.Width * texture.Height];
            Sequence.Range(texels.Length, i => texels[i] = new Vector4(texture.Rgba[i * RGBA_BYTES], texture.Rgba[i * RGBA_BYTES + GREEN],
                texture.Rgba[i * RGBA_BYTES + BLUE], texture.Rgba[i * RGBA_BYTES + ALPHA]) / byte.MaxValue);
            _scrollTextures.Add(texture, texels);
        }

        var fragments = new List<ScrollPixel>();
        var width = texture.Width;
        var height = texture.Height;
        _recordUv = (pixel, uv) =>
        {
            var x = (uv.X - MathF.Floor(uv.X)) * width - HALF;
            var left = (int)MathF.Floor(x);
            fragments.Add(new(pixel, (left + width) % width, (left + UNIT) % width, x - left,
                (uv.Y - MathF.Floor(uv.Y)) * height - HALF));
        };
        try
        {
            Mesh(models, part.Material, world, colors, part.Indices, Matrix4x4.Identity, center);
            FinishLayer();
        }
        finally { _recordUv = null; }

        return _Scroll(fragments.ToArray(), new Vector4(tint.r, tint.g, tint.b, tint.a), scroll, texels, width, height, additive);
    }

    private Action<double> _Scroll(ScrollPixel[] pixels, Vector4 color, HandheldTextureScroll scroll, Vector4[] texels, int width, int height, bool additive)
    {
        return seconds =>
        {
            var v = scroll.At(seconds).Y;
            var offset = (v - MathF.Floor(v)) * height;
            Sequence.Range(pixels.Length, i =>
            {
                var p = pixels[i];
                var y = p.Y + offset;
                var row = (int)MathF.Floor(y);
                var mix = y - row;
                var top = row < MIN_COLUMN
                    ? row + height
                    : row >= height
                        ? row - height
                        : row;
                var bottom = top + UNIT == height ? FIRST_PIXEL : top + UNIT;
                top *= width;
                bottom *= width;
                var sample = Vector4.Lerp(Vector4.Lerp(texels[top + p.Left], texels[top + p.Right], p.Mix),
                    Vector4.Lerp(texels[bottom + p.Left], texels[bottom + p.Right], p.Mix), mix) * color;
                ref var dst = ref _pixels[p.Pixel];
                dst = additive ? Vector4.Min(Vector4.One, dst + sample.W * sample) : _Blend(dst, sample);
            });
        };
    }
}
