using System.Numerics;
using Boom.Remake.Assets;
using SDL;

namespace Boom.Remake.Display;

internal sealed record HandheldMeshBatch(CookedModels Models, MeshPart Part, Vector3[] World, SDL_Vertex[] Colors, Vector3 Center, float Radius)
{
    private const float HALF = .5f;
    public Vector3 Center { get; private set; } = Center;
    public float Radius { get; private set; } = Radius;
    private Vector3[]? Normals { get; init; }
    private HandheldDepth.Lighting? Lights { get; init; }

    public static IEnumerable<HandheldMeshBatch> Create(CookedModels models, IEnumerable<MeshInstance> instances, FieldLight[]? sceneLights = null) =>
        instances.SelectMany(m => Create(models, m.Mesh, m.Transform, m.Item.LightMask, sceneLights));

    public static IEnumerable<HandheldMeshBatch> Create(CookedModels models, SceneMesh mesh, Matrix4x4 transform, uint mask, FieldLight[]? sceneLights) =>
        models.Visible(mesh).Select(part =>
        {
            var world = Array.ConvertAll(part.Positions, p => Vector3.Transform(p, transform));
            var tint = models.Tint.GetValueOrDefault(part.Material, Vector4.One);
            var colors = part.TexCoords.Select((uv, i) =>
            {
                var color = models.VertexColor(part.Material, part.Colors[i]) * tint;
                return new SDL_Vertex { color = new() { r = color.X, g = color.Y, b = color.Z, a = color.W },
                    tex_coord = new() { x = uv.X, y = uv.Y } };
            }).ToArray();
            var min = world.Aggregate(Vector3.Min);
            var max = world.Aggregate(Vector3.Max);
            var lights = sceneLights != null && models.Lit.Contains(part.Material) ? HandheldDepth.Lighting.Select(sceneLights, mask) : null;
            var normals = lights != null && Matrix4x4.Invert(transform, out var inv) ?
                Array.ConvertAll(part.Normals, n => Vector3.TransformNormal(n, Matrix4x4.Transpose(inv))) : null;
            return new HandheldMeshBatch(models, part, world, colors, (min + max) * HALF, Vector3.Distance(min, max) * HALF)
                { Normals = normals, Lights = lights };
        });

    public void Pose(Matrix4x4[] skin)
    {
        if (World.Length == default || Part.Skin.Value is not {} weights)
            return;

        var min = new Vector3(float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity);
        Collections.Sequence.Range(World.Length, i =>
        {
            var point = weights[i].Apply(Part.Positions[i], skin);
            World[i] = point;
            min = Vector3.Min(min, point);
            max = Vector3.Max(max, point);
            if (Normals != null)
                Normals[i] = weights[i].ApplyNormal(Part.Normals[i], skin);
        });
        Center = (min + max) * HALF;
        Radius = Vector3.Distance(min, max) * HALF;
    }

    public void Draw(IHandheldScene canvas, Matrix4x4? transform = null) =>
        canvas.Mesh(Models, Part.Material, World, Colors, Part.Indices, transform ?? Matrix4x4.Identity, Center, normals: Normals, lights: Lights);
}
