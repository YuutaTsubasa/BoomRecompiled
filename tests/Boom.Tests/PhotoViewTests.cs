using System.Numerics;
using Boom.Launcher;
using Boom.Wiiu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class PhotoViewTests
{
    private const float DOWN = -15, TOLERANCE = .00001f, LEVEL = 0;
    private const int STILL = 0, LEFT = -48, RIGHT = 90, REVERSE = 180, BANK = 20, LIMIT = 80;

    private static void _Near(float expected, float actual) => Equal(true, MathF.Abs(actual - expected) < TOLERANCE);

    internal static void Run()
    {
        var tilt = Quaternion.CreateFromAxisAngle(Vector3.UnitX, float.DegreesToRadians(DOWN));
        var view = new PhotoView(Vector3.UnitX, Vector3.Transform(Vector3.UnitY, tilt),
            Vector3.Transform(Vector3.UnitZ, tilt), Vector3.Zero);
        var turn = new CameraPose(LEVEL, LEVEL, LEVEL, LEFT, STILL, STILL, HiddenHero.None);
        var turned = view.Move(turn);
        _Near(LEVEL, turned.Right.Z);
        _Near(view.Forward.Z, turned.Forward.Z);
        _Near(LEVEL, Vector3.Dot(turned.Right, turned.Forward));
        var rolled = view.Move(turn with { Roll = BANK });
        Equal(true, rolled.Valid && rolled.Right.Z > LEVEL);
        _Near(LEVEL, Vector3.Distance(turned.Forward, rolled.Forward));
        Equal(turned.Position, rolled.Position);
        Equal(view, view.Move(turn.Apply(CameraMove.Reset)));
        Equal(turn, turn.Apply(CameraMove.RollRight).Apply(CameraMove.RollLeft));
        _Movement(view);
    }

    private static void _Movement(PhotoView view)
    {
        var heading = new CameraPose(LEVEL, LEVEL, LEVEL, RIGHT, -LIMIT, STILL, HiddenHero.None);
        var step = new CameraDelta(STILL, CameraDelta.UNITS_PER_STEP, STILL, STILL, STILL, STILL);
        var moved = view.Move(heading.Apply(CameraMove.Fly, step));
        _Near(CameraPose.DISTANCE, moved.Position.X);
        _Near(LEVEL, moved.Position.Y);
        _Near(LEVEL, moved.Position.Z);
        Equal(true, moved.Up.Z > LEVEL);
        var raised = view.Move(heading.Apply(CameraMove.Raise));
        Equal(Vector3.UnitZ * CameraPose.DISTANCE, raised.Position);
        var vertical = new PhotoView(Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitY, Vector3.Zero);
        Equal(true, vertical.Move(heading with { Yaw = REVERSE }).Valid);
    }
}
