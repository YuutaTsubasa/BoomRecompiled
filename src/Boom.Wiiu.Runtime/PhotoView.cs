using System.Numerics;
using Boom.Launcher;

namespace Boom.Wiiu;

internal readonly record struct PhotoView(Vector3 Right, Vector3 Forward, Vector3 Up, Vector3 Position)
{
    private const float LEVEL = 0, UNIT = 1, EPSILON = .025f, VERTICAL = 1e-8f, MAX_PITCH = 89;
    private static bool _Unit(Vector3 v) => Math.Abs(v.LengthSquared() - UNIT) < EPSILON;
    internal bool Valid => _Unit(Right) && _Unit(Forward) && _Unit(Up) && float.IsFinite(Position.LengthSquared());

    private Vector3 _HorizontalRight()
    {
        var horizontal = Vector3.Cross(Forward, Vector3.UnitZ);
        if (horizontal.LengthSquared() < VERTICAL) horizontal = Right with { Z = LEVEL };

        return horizontal.LengthSquared() < VERTICAL ? Vector3.UnitX : Vector3.Normalize(horizontal);
    }

    internal PhotoView Move(CameraPose pose)
    {
        if (pose == default) return this;

        var right = _HorizontalRight();
        var ahead = Vector3.Cross(Vector3.UnitZ, right);
        var offset = right * pose.X + ahead * pose.Y + Vector3.UnitZ * pose.Z;
        var yaw = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, float.DegreesToRadians(-pose.Yaw));
        var levelRight = Vector3.Transform(right, yaw);
        var heading = Vector3.Transform(ahead, yaw);
        var originalPitch = float.RadiansToDegrees(MathF.Atan2(Forward.Z, new Vector2(Forward.X, Forward.Y).Length()));
        var pitch = Math.Clamp(originalPitch + pose.Pitch, -MAX_PITCH, MAX_PITCH);
        var (sin, cos) = MathF.SinCos(float.DegreesToRadians(pitch));
        var forward = heading * cos + Vector3.UnitZ * sin;
        var roll = Quaternion.CreateFromAxisAngle(forward, float.DegreesToRadians(-pose.Roll));
        var rolledRight = Vector3.Transform(levelRight, roll);
        return new(rolledRight, forward, Vector3.Cross(rolledRight, forward), Position + offset * CameraPose.DISTANCE);
    }
}
