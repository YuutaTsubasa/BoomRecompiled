using Boom.Titles.Assets;

namespace Boom.Titles.Display;

internal sealed partial class HandheldTitleScene
{
    private const string TOUCH_OBJECT = "STATIC_Start", TOUCH_SCREEN = "Start";
    private const int MAX_FRONTEND_BYTES = 64 * 1024 * 1024;

    internal static SurfaceMap? TouchPreview(GameDisc disc)
    {
        var fireMap = string.Format(SCENE_PATH, FIRE_MAP);
        var crystalMap = string.Format(SCENE_PATH, CRYSTAL_MAP);
        var asset = Array.Find(disc.Assets, a => a.Path == fireMap || a.Path == crystalMap);
        if (asset == null || asset.Bytes is <= 0 or > MAX_FRONTEND_BYTES) return null;

        using var stream = new MemoryStream((int)asset.Bytes);
        asset.Copy(stream);
        if (stream.Length != asset.Bytes) return null;

        var data = stream.GetBuffer();
        var scene = CookedScene.Read(data);
        var root = scene.Objects.Single(o => o.Name == TOUCH_OBJECT);
        var models = CookedModels.Read(data);
        var fire = asset.Path == fireMap;
        var pathEnd = SEPARATOR + TOUCH_SCREEN + (fire ? ANIMATION_SUFFIX : IDLE_ANIMATION);
        var animation = models.Animations.Single(a => a.Key.EndsWith(pathEnd, StringComparison.OrdinalIgnoreCase));
        var pose = animation.Value.Take(TOUCH_SCREEN + IDLE_SUFFIX);
        return CropTouchArt(_Art(models, root, pose).Initial, fire);
    }

    internal static SurfaceMap? CropTouchArt(SurfaceMap art, bool fire)
    {
        const int rgba = 4, aspectWidth = 4, aspectHeight = 3, fireWidth = 224, crystalWidth = 256;
        var width = fire ? fireWidth : crystalWidth;
        var height = width * aspectHeight / aspectWidth;
        if (art.Width < width || art.Height < height) return null;

        var left = (art.Width - width) / HALF;
        var top = (art.Height - height) / HALF;
        var row = width * rgba;
        var pixels = new byte[row * height];
        Enumerable.Range(FIRST_LAYER, height).ToList().ForEach(y =>
            art.Rgba.AsSpan(((top + y) * art.Width + left) * rgba, row).CopyTo(pixels.AsSpan(y * row)));
        return new(width, height, pixels);
    }
}
