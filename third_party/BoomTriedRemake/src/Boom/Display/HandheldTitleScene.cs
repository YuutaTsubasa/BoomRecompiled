using System.Numerics;
using Boom.Remake.Assets;

namespace Boom.Remake.Display;

internal sealed partial class HandheldTitleScene
{
    private const int WIDTH = 400, HEIGHT = 240, HALF = 2;
    private const float NEAR = .1f, FAR = 2000f, DEGREES = 180f, ONE = 1f;
    private readonly HandheldMeshBatch[] _terrain;
    private readonly CameraSequence _camera;
    public Artwork Logo { get; }

    public HandheldTitleScene(GameDisc disc, bool fire)
    {
        var path = fire ? "WorldMap/Frontend" : "Frontend/Map";
        var source = $"/Levels/{path}/All_Combined.asan.cooked";
        var (models, scene) = Read(source);
        _camera = CameraSequence.FromDirector(
            disc.Assets.Single(a => a.Path == $"/Scripts/Levels/{path}/Director.xmb"), models, "Cutscene_TitleScreen_CameraCycle");
        var logo = scene.Objects.Single(o => o.Name == "STATIC_Title").Children.Single(o => o.Name == "STATIC_TitleHandleEN");
        Logo = _Art(models, logo, Idle("Title"));
        PoseClip Idle(string screen)
        {
            var pathEnd = "/" + screen + (fire ? ".anim" : "_Idle.anim");
            return models.Animations.Single(a => a.Key.EndsWith(pathEnd, StringComparison.OrdinalIgnoreCase)).Value.Take(screen + "_Idle");
        }
        const uint ROUTE_MESH = 3177738031;
        var parameters = Xmb.Read(disc.Assets.Single(a => a.Path == $"/Scripts/Levels/{path}/LevelParams.xmb"));
        var island = parameters.SelectMany(n => n.Descendants()).Single(n => n.Text("Id") == (fire ? "KodiakIsland" : "SeasideIsland") && n.Text("File") != null);
        var (world, placement) = Read("/" + island.Text("File"));
        var overlays = island.Children.Where(n => n.Kind == Xmb.Hash("Node")).SelectMany(n => n.Attributes)
            .Where(a => a.Key == ROUTE_MESH).Select(a => a.Text).OfType<string>().ToHashSet(StringComparer.Ordinal);
        _terrain = HandheldMeshBatch.Create(world, world.DisplayedInstances(placement, item => !overlays.Contains(item.Name))).ToArray();

        (CookedModels, CookedScene) Read(string assetPath)
        {
            var asset = disc.Assets.Single(a => a.Path == assetPath);
            using var stream = new MemoryStream(checked((int)asset.Bytes));
            asset.Copy(stream);
            var data = stream.GetBuffer();
            return (CookedModels.Read(data), CookedScene.Read(data));
        }
    }

    public SurfaceMap Frame(double seconds)
    {
        var (pose, fov) = _camera.At(seconds);
        if (!Matrix4x4.Invert(pose, out var view))
            throw new InvalidDataException("Singular title camera.");
        var projection = Matrix4x4.CreatePerspectiveFieldOfView(fov * MathF.PI / DEGREES, (float)WIDTH / HEIGHT, NEAR, FAR);
        var canvas = new OfflineScene { MaterialSeconds = seconds };
        canvas.Begin(WIDTH, HEIGHT, view, projection);
        Array.ForEach(_terrain, b =>
        {
            var center = Vector3.Transform(b.Center, view);
            var depth = -center.Z;
            if (depth + b.Radius > NEAR && depth - b.Radius < FAR &&
                Math.Abs(center.X) < Math.Max(default, depth + b.Radius) / projection.M11 + b.Radius &&
                Math.Abs(center.Y) < Math.Max(default, depth + b.Radius) / projection.M22 + b.Radius)
                b.Draw(canvas);
        });
        return canvas.Finish();
    }
}
