using System.Numerics;

namespace Boom.Remake.Assets;

public readonly record struct HandheldWeatherVolume(Matrix4x4 Inverse, Vector3 Min, Vector3 Max)
{
    private const float HALF = 0.5f, ZERO_SPAN = 0f, DEPTH_SCALE = 1f;

    public bool Contains(Vector3 position)
    {
        var local = Vector3.Transform(position, Inverse);
        return Vector3.Clamp(local, Min, Max) == local;
    }

    public static Matrix4x4? FitOverlay(Vector3 min, Vector3 max, Vector2 viewport, Vector3 cameraPlane, Matrix4x4 cameraToWorld)
    {
        var size = max - min;
        if (!(size.X > ZERO_SPAN && size.Y > ZERO_SPAN && viewport.X > ZERO_SPAN && viewport.Y > ZERO_SPAN))
            return null;

        return Matrix4x4.CreateTranslation(-(min + max) * HALF)
            * Matrix4x4.CreateScale(viewport.X / size.X, viewport.Y / size.Y, DEPTH_SCALE)
            * Matrix4x4.CreateTranslation(cameraPlane) * cameraToWorld;
    }
}
