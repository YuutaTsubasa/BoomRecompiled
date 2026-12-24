using System.Numerics;
using Boom.Titles.Assets;
using SDL;

namespace Boom.Titles.Display;

internal readonly record struct HandheldMeshBatch(CookedModels Models, MeshPart Part, Vector3[] World, SDL_Vertex[] Colors, Vector3 Center, float Radius)
{
    private const float HALF = .5f;
    public static IEnumerable<HandheldMeshBatch> Create(CookedModels models, IEnumerable<MeshInstance> instances) =>
        instances.SelectMany(m => Create(models, m.Mesh, m.Transform));

    public static IEnumerable<HandheldMeshBatch> Create(CookedModels models, SceneMesh mesh, Matrix4x4 transform) =>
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
            return new HandheldMeshBatch(models, part, world, colors, (min + max) * HALF, Vector3.Distance(min, max) * HALF);
        });

    public void Draw(OfflineScene canvas, Matrix4x4? transform = null) =>
        canvas.Mesh(Models, Part.Material, World, Colors, Part.Indices, transform ?? Matrix4x4.Identity, Center);
}
