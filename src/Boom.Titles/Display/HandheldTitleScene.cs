using System.Numerics;
using Boom.Titles.Assets;

namespace Boom.Titles.Display;

internal sealed partial class HandheldTitleScene
{
    private const string FIRE_MAP = "WorldMap/Frontend";
    private const string CRYSTAL_MAP = "Frontend/Map";
    private const string SCENE_PATH = "/Levels/{0}/All_Combined.asan.cooked";
    private const string DIRECTOR_PATH = "/Scripts/Levels/{0}/Director.xmb";
    private const string CAMERA_CYCLE = "Cutscene_TitleScreen_CameraCycle";
    private const string TITLE_OBJECT = "STATIC_Title";
    private const string TITLE_HANDLE = "STATIC_TitleHandleEN";
    private const string TITLE_SCREEN = "Title";
    private const string SEPARATOR = "/";
    private const string ANIMATION_SUFFIX = ".anim";
    private const string IDLE_ANIMATION = "_Idle.anim";
    private const string IDLE_SUFFIX = "_Idle";
    private const string PARAMS_PATH = "/Scripts/Levels/{0}/LevelParams.xmb";
    private const string IDENTIFIER = "Id";
    private const string FIRE_ISLAND = "KodiakIsland";
    private const string CRYSTAL_ISLAND = "SeasideIsland";
    private const string FILE = "File";
    private const string NODE = "Node";
    private const float NEAR_LIMIT = 0;
    private const int WIDTH = 400, HEIGHT = 240, HALF = 2;
    private const float NEAR = .1f, FAR = 2000f, DEGREES = 180f, MIN_SIZE = 1f;
    private readonly HandheldMeshBatch[] _terrain;
    private readonly CameraSequence _camera;
    private readonly OfflineScene _canvas = new();
    private readonly SurfaceMap _frame = SoftwareCanvas.Create(WIDTH, HEIGHT);
    private const string TAGLINE = "STATIC_SonicTaglineEN";
    public Artwork Logo { get; }
    public SurfaceMap? Subtitle { get; }

    private static (SceneObject Logo, PoseClip Pose) _Title(CookedModels models, CookedScene scene, bool fire)
    {
        var logo = scene.Objects.Single(o => o.Name == TITLE_OBJECT).Children.Single(o => o.Name == TITLE_HANDLE);
        var pathEnd = SEPARATOR + TITLE_SCREEN + (fire ? ANIMATION_SUFFIX : IDLE_ANIMATION);
        var animation = models.Animations.Single(a => a.Key.EndsWith(pathEnd, StringComparison.OrdinalIgnoreCase));
        return (logo, animation.Value.Take(TITLE_SCREEN + IDLE_SUFFIX));
    }

    private static SurfaceMap? _Subtitle(CookedModels models, SceneObject logo, PoseClip pose)
    {
        var subtitle = Array.Find(logo.Children, child => child.Name == TAGLINE);
        return subtitle.Name == TAGLINE ? _Art(models, subtitle, pose).Initial : null;
    }

    internal static SurfaceMap? ReadSubtitle(byte[] data, bool fire)
    {
        var models = CookedModels.Read(data);
        var (logo, pose) = _Title(models, CookedScene.Read(data), fire);
        return _Subtitle(models, logo, pose);
    }

    public HandheldTitleScene(GameDisc disc, bool fire)
    {
        var path = fire ? FIRE_MAP : CRYSTAL_MAP;
        var source = string.Format(SCENE_PATH, path);
        var (models, scene) = Read(source);
        _camera = CameraSequence.FromDirector(
            disc.Assets.Single(a => a.Path == string.Format(DIRECTOR_PATH, path)), models, CAMERA_CYCLE);
        var (logo, titlePose) = _Title(models, scene, fire);
        Logo = _Art(models, logo, titlePose);
        Subtitle = _Subtitle(models, logo, titlePose);

        const uint ROUTE_MESH = 3177738031;
        var parameters = Xmb.Read(disc.Assets.Single(a => a.Path == string.Format(PARAMS_PATH, path)));
        var island = parameters.SelectMany(n => n.Descendants()).Single(n => n.Text(IDENTIFIER) == (fire ? FIRE_ISLAND : CRYSTAL_ISLAND) && n.Text(FILE) != null);
        var (world, placement) = Read(SEPARATOR + island.Text(FILE));
        var overlays = island.Children.Where(n => n.Kind == Xmb.Hash(NODE)).SelectMany(n => n.Attributes)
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

    public SurfaceMap Frame(double seconds, double cameraSeconds)
    {
        var (pose, fov) = _camera.At(cameraSeconds);
        if (!Matrix4x4.Invert(pose, out var view))
            throw new InvalidDataException("Singular title camera.");

        var projection = Matrix4x4.CreatePerspectiveFieldOfView(fov * MathF.PI / DEGREES, (float)WIDTH / HEIGHT, NEAR, FAR);
        _canvas.MaterialSeconds = seconds;
        _canvas.Begin(WIDTH, HEIGHT, view, projection);
        Array.ForEach(_terrain, b =>
        {
            var center = Vector3.Transform(b.Center, view);
            var depth = -center.Z;
            if (depth + b.Radius > NEAR && depth - b.Radius < FAR &&
                Math.Abs(center.X) < Math.Max(NEAR_LIMIT, depth + b.Radius) / projection.M11 + b.Radius &&
                Math.Abs(center.Y) < Math.Max(NEAR_LIMIT, depth + b.Radius) / projection.M22 + b.Radius)
                b.Draw(_canvas);
        });
        return _canvas.Finish(_frame);
    }
}
