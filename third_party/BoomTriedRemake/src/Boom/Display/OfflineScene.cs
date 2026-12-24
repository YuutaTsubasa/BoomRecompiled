using System.Numerics;
using Boom.Remake.Assets;
using Boom.Remake.Collections;
using SDL;

namespace Boom.Remake.Display;

internal sealed partial class OfflineScene : IHandheldScene
{
    private enum Pass { Silhouette, Mask, Opaque, Cutout, Solid, Blend, Add, Marker }
    private readonly record struct Vertex(Vector4 Clip, Vector4 Tint, Vector2 UV, float Section);
    private sealed record Draw(Vertex[] Vertices, int[] Indices, SurfaceMap? Texture, bool Burrow, Pass Pass, float Distance);

    private const int ONE = 1, TWO = 2, THREE = 3, FOUR = 4;
    private const float HALF = .5f, FULL = .999f;
    private Matrix4x4 _camera, _view;
    private int _width, _height;
    private Vector4[] _pixels = [];
    private float[] _z = [];
    private bool[] _mask = [];
    private readonly List<Draw> _later = [];
    public double MaterialSeconds { private get; set; }
    public int Calls { get; private set; }
    public int Triangles { get; private set; }
    public int Visible { get; private set; }

    public void Begin(int width, int height, Matrix4x4 view, Matrix4x4 projection)
    {
        _transparent = false;
        Calls = Triangles = Visible = default;
        _view = view;
        _camera = view * projection;
        _width = width;
        _height = height;
        var count = checked(width * height);
        if (_pixels.Length != count)
        {
            _pixels = new Vector4[count];
            _z = new float[count];
            _mask = new bool[count];
        }
        else
            Array.Clear(_mask);
        _later.Clear();
        var sky = System.Drawing.Color.FromArgb(GameWindow.SKY);
        Array.Fill(_pixels, new Vector4(sky.R, sky.G, sky.B, sky.A) / byte.MaxValue);
        Array.Fill(_z, ONE);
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
        Array.Fill(_z, ONE);
    }

    public Vector4[] CaptureColors() => _pixels.ToArray();
    public void RestoreColors(Vector4[] colors) => colors.CopyTo(_pixels, default);

    public void ClearOpaque(Vector4 color) => Array.Fill(_pixels, color);

    private void _FlushBlending()
    {
        Array.ForEach(_later.OrderBy(d => d.Pass == Pass.Marker).ThenByDescending(d => d.Distance).ToArray(), _Draw);
        _later.Clear();
    }

    public void Silhouette(HandheldDepth.MaskMesh[] meshes) => _Geometry(meshes, Pass.Silhouette);
    public void BurrowMask(HandheldDepth.MaskMesh[] meshes) => _Geometry(meshes, Pass.Mask);

    private void _Geometry(HandheldDepth.MaskMesh[] meshes, Pass pass) => Array.ForEach(meshes, m =>
    {
        var pose = m.Model * _camera;
        var vertices = Array.ConvertAll(m.Positions, v => new Vertex(Vector4.Transform(new Vector4(v, ONE), pose), default, default, default));
        _Draw(new(vertices, m.Indices, null, false, pass, default));
    });

    public void Mesh(CookedModels models, uint material, Vector3[] positions, SDL_Vertex[] attributes, int[] indices,
        Matrix4x4 model, Vector3 center, float? cutZ = null, bool reticle = false, bool withinBurrow = false,
        Vector3[]? normals = null, HandheldDepth.Lighting? lights = null)
    {
        Calls++;
        Triangles += indices.Length / THREE;
        var pose = model * _camera;
        var uvOffset = models.UvOffset(material, MaterialSeconds);
        var normalPose = Matrix4x4.Invert(model, out var inverse) ? Matrix4x4.Transpose(inverse) : model;
        var vertices = new Vertex[positions.Length];
        Sequence.Range(vertices.Length, i =>
        {
            var attr = attributes[i];
            var color = attr.color;
            var tint = new Vector3(color.r, color.g, color.b);
            if (normals != null && lights != null)
            {
                var n = Vector3.TransformNormal(normals[i], normalPose);
                var unit = n.LengthSquared() > default(float) ? Vector3.Normalize(n) : Vector3.Zero;
                var light = lights.Ambient;
                const int SLOTS = 8;
                Sequence.Range(Math.Min(SLOTS, lights.Suns.Length), j =>
                {
                    var lamp = lights.Suns[j];
                    light += Math.Max(default, Vector3.Dot(unit, Vector3.Normalize(lamp.ToLight))) * lamp.Color;
                });
                tint = Vector3.Clamp(tint * light, Vector3.Zero, Vector3.One);
            }
            vertices[i] = new(Vector4.Transform(new Vector4(positions[i], ONE), pose), new(tint, color.a),
                new Vector2(attr.tex_coord.x, attr.tex_coord.y) + uvOffset, cutZ.HasValue ? cutZ.Value - positions[i].Z : ONE);
        });
        var map = models.Materials.TryGetValue(material, out var id) ? models.Textures.GetValueOrDefault(id)?.Value : null;
        var add = models.Additive.Contains(material);
        var blend = models.AlphaBlend.Contains(material);
        var pass = models.Opaque.Contains(material) ? Pass.Opaque : blend ? Pass.Solid : Pass.Cutout;
        var draw = new Draw(vertices, indices, map, withinBurrow, pass, -Vector3.Transform(center, model * _view).Z);
        if (!reticle && !add)
            _Draw(draw);
        if (!reticle && !blend)
            return;
        _later.Add(draw with { Pass = reticle ? Pass.Marker : add ? Pass.Add : Pass.Blend });
    }

    public SurfaceMap Finish(SurfaceMap? destination = null)
    {
        _FlushBlending();
        var map = destination ?? SoftwareCanvas.Create(_width, _height);
        if (map.Width != _width || map.Height != _height || map.Rgba.Length != checked(_pixels.Length * FOUR))
            throw new ArgumentException("The output surface must match the scene.", nameof(destination));
        var rgba = map.Rgba;
        Sequence.Range(_pixels.Length, i =>
        {
            var pixel = Vector4.Clamp(_pixels[i], Vector4.Zero, Vector4.One) * byte.MaxValue;
            rgba[i * FOUR] = (byte)MathF.Round(pixel.X);
            rgba[i * FOUR + ONE] = (byte)MathF.Round(pixel.Y);
            rgba[i * FOUR + TWO] = (byte)MathF.Round(pixel.Z);
            rgba[i * FOUR + THREE] = _transparent ? (byte)MathF.Round(pixel.W) : byte.MaxValue;
        });
        return map;
    }
}
