using System.Numerics;
using Boom.Titles.Assets;

namespace Boom.Titles.Display;

internal sealed partial class HandheldTitleScene
{
    internal readonly record struct Artwork(SurfaceMap Initial, Func<double, SurfaceMap>? Animation = null)
    {
        public SurfaceMap At(double seconds) => Animation == null || seconds == START_TIME ? Initial : Animation(seconds);
    }

    private readonly record struct Layer(HandheldMeshBatch[] Parts, Vector3 Pivot, (float Degrees, float Period)? Rotation)
    {
        public Matrix4x4 Transform(double seconds) => Rotation is {} r
            ? Matrix4x4.CreateRotationY((float)(seconds % r.Period / r.Period) * r.Degrees * MathF.PI / DEGREES, Pivot)
            : Matrix4x4.Identity;
    }
    private const double START_TIME = 0;
    private const int FIRST_LAYER = 0;
    private const float ORIGIN = 0;

    private static Artwork _Art(CookedModels models, SceneObject root, PoseClip pose)
    {
        var layers = Layers(root, Matrix4x4.Identity).ToArray();
        var min = layers.SelectMany(l => l.Parts).SelectMany(p => p.World).Aggregate(Vector3.Min);
        var max = layers.SelectMany(l => l.Parts).SelectMany(p => p.World).Aggregate(Vector3.Max);
        var center = (min + max) / HALF;
        var size = max - min;
        var eyeZ = max.Z + MIN_SIZE;
        var projection = Matrix4x4.CreateOrthographic(size.X, size.Y, NEAR, FAR);
        var height = Math.Max((int)MathF.Round(WIDTH * size.Y / size.X), (int)MIN_SIZE);
        var view = Matrix4x4.CreateTranslation(-center.X, -center.Y, -eyeZ);
        var canvas = new OfflineScene();
        canvas.Begin(WIDTH, height, view, projection);
        canvas.ClearTransparent();
        var backdrop = layers.TakeWhile(l => !l.Rotation.HasValue && l.Parts.All(b => !models.Scrolls.ContainsKey(b.Part.Material))).ToArray();
        Array.ForEach(backdrop, l => Paint(l, START_TIME));
        var remaining = layers.Skip(backdrop.Length).ToArray();
        if (remaining.Length == FIRST_LAYER)
            return new(canvas.Finish());

        var colors = canvas.CaptureColors();
        var draw = remaining.Select<Layer, Action<double>>(l =>
        {
            if (l.Rotation == null && l.Parts is [var batch] &&
                canvas.VerticalScroll(models, batch.Part, batch.World, batch.Colors, batch.Center) is {} scroll)
                return scroll;

            return seconds => Paint(l, seconds);
        }).ToArray();
        return new(Frame(START_TIME), Frame);

        SurfaceMap Frame(double seconds)
        {
            canvas.MaterialSeconds = seconds;
            canvas.RestoreColors(colors);
            Array.ForEach(draw, paint => paint(seconds));
            return canvas.Finish();
        }

        void Paint(Layer layer, double seconds)
        {
            var transform = layer.Transform(seconds);
            Array.ForEach(layer.Parts, b => b.Draw(canvas, transform));
            canvas.FinishLayer();
        }

        IEnumerable<Layer> Layers(SceneObject obj, Matrix4x4 parent)
        {
            var local = pose.Tracks.TryGetValue(Xmb.Hash(obj.Name), out var t) ? t.Sample(obj.Transform, ORIGIN) : obj.Transform;
            var world = local * parent;
            var children = obj.Children.SelectMany(child => Layers(child, world));
            if (!models.Geometry.TryGetValue(obj.Definition, out var id))
                return children;

            var parts = HandheldMeshBatch.Create(models, [new(obj, models.Meshes[id], world)]).ToArray();
            return parts.Length == FIRST_LAYER ? children : children.Prepend(new(parts, world.Translation, obj.YRotation));
        }
    }
}
