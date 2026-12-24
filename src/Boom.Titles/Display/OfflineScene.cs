using System.Numerics;
using Boom.Titles.Assets;
using Boom.Titles.Collections;
using SDL;

namespace Boom.Titles.Display;

internal sealed partial class OfflineScene
{
    private enum Pass { Opaque, Cutout, Solid, Blend, Add }
    private readonly record struct Vertex(Vector4 Clip, Vector4 Tint, Vector2 UV);
    private readonly record struct Draw(Vertex[] Vertices, int[] Indices, SurfaceMap? Texture, Pass Pass, float Distance);
    private const int START = 0;

    private const int UNIT = 1, GREEN = 1, BLUE = 2, ALPHA = 3, RGBA_BYTES = 4, TRIANGLE_SIZE = 3;
    private const float HALF = .5f, FULL = .999f;
    private Matrix4x4 _camera, _view;
    private int _width, _height;
    private Vector4[] _pixels = [];
    private float[] _z = [];
    private const int SKY = 0x132840;
    private readonly List<Draw> _later = [];
    public double MaterialSeconds { private get; set; }

    public void Begin(int width, int height, Matrix4x4 view, Matrix4x4 projection)
    {
        _transparent = false;
        _view = view;
        _camera = view * projection;
        _width = width;
        _height = height;
        var count = checked(width * height);
        if (_pixels.Length != count)
        {
            _pixels = new Vector4[count];
            _z = new float[count];
        }

        _later.Clear();
        var sky = System.Drawing.Color.FromArgb(SKY);
        Array.Fill(_pixels, new Vector4(sky.R, sky.G, sky.B, sky.A) / byte.MaxValue);
        Array.Fill(_z, UNIT);
    }

    private bool _transparent;
    public void ClearTransparent()
    {
        _transparent = true;
        Array.Clear(_pixels);
    }

    public void FinishLayer()
    {
        _FlushBlending();
        Array.Fill(_z, UNIT);
    }

    public Vector4[] CaptureColors() => _pixels.ToArray();
    public void RestoreColors(Vector4[] colors) => colors.CopyTo(_pixels, START);

    private void _FlushBlending()
    {
        Array.ForEach(_later.OrderByDescending(d => d.Distance).ToArray(), _Draw);
        _later.Clear();
    }

    public void Mesh(CookedModels models, uint material, Vector3[] positions, SDL_Vertex[] attributes, int[] indices,
        Matrix4x4 model, Vector3 center)
    {
        var pose = model * _camera;
        var uvOffset = models.UvOffset(material, MaterialSeconds);
        var vertices = new Vertex[positions.Length];
        Sequence.Range(vertices.Length, i =>
        {
            var attr = attributes[i];
            var color = attr.color;
            var tint = new Vector3(color.r, color.g, color.b);
            vertices[i] = new(Vector4.Transform(new Vector4(positions[i], UNIT), pose), new(tint, color.a),
                new Vector2(attr.tex_coord.x, attr.tex_coord.y) + uvOffset);
        });
        var map = models.Materials.TryGetValue(material, out var id) ? models.Textures.GetValueOrDefault(id)?.Value : null;
        var add = models.Additive.Contains(material);
        var blend = models.AlphaBlend.Contains(material);
        var pass = models.Opaque.Contains(material)
            ? Pass.Opaque
            : blend
                ? Pass.Solid
                : Pass.Cutout;
        var draw = new Draw(vertices, indices, map, pass, -Vector3.Transform(center, model * _view).Z);
        if (!add)
            _Draw(draw);
        if (!blend)
            return;

        _later.Add(draw with { Pass = add ? Pass.Add : Pass.Blend });
    }

    public SurfaceMap Finish(SurfaceMap? destination = null)
    {
        _FlushBlending();
        var map = destination ?? SoftwareCanvas.Create(_width, _height);
        if (map.Width != _width || map.Height != _height || map.Rgba.Length != checked(_pixels.Length * RGBA_BYTES))
            throw new ArgumentException("The output surface must match the scene.", nameof(destination));

        var rgba = map.Rgba;
        Sequence.Range(_pixels.Length, i =>
        {
            var pixel = Vector4.Clamp(_pixels[i], Vector4.Zero, Vector4.One) * byte.MaxValue;
            rgba[i * RGBA_BYTES] = (byte)MathF.Round(pixel.X);
            rgba[i * RGBA_BYTES + GREEN] = (byte)MathF.Round(pixel.Y);
            rgba[i * RGBA_BYTES + BLUE] = (byte)MathF.Round(pixel.Z);
            rgba[i * RGBA_BYTES + ALPHA] = _transparent ? (byte)MathF.Round(pixel.W) : byte.MaxValue;
        });
        return map;
    }
}
