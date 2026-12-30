using Boom.Launcher;
using static SDL.SDL_Scancode;
using static SDL.SDL_GamepadAxis;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class PhotoStudioTests
{
    private const uint SCENE = 0xFF162635, HUD = 0xFF243444;
    private const int FIRST = 0, PIXEL = 1, PREVIOUS = -1, NEXT = 1, LIMIT = 50;
    private const float TRAVEL_METRES = 30;
    private const int ROW_STEPS = (int)(TRAVEL_METRES / CameraPose.DISTANCE);
    private const int FLIGHT_STEPS = ROW_STEPS * CameraDelta.UNITS_PER_STEP / CameraDelta.MAX_TRAVEL;
    private const float CENTER = 0, EDGE = 1, DRAG = 10;
    private static readonly (uint[], int, int) TV = ([HUD], PIXEL, PIXEL);

    internal static void Run()
    {
        var preview = MenuPreview.Television(pad => pad ? null : TV, true, [SCENE])!;
        var studio = new PhotoStudio(preview.Photo!);
        Equal(SCENE, studio.Render(PIXEL, PIXEL)[FIRST]);
        Equal(true, ReferenceEquals(preview.Photo!.Clean, studio.Preview(PIXEL, PIXEL)));
        studio.Select(PREVIOUS);
        Equal(PhotoTool.Grid, studio.Tool);
        studio.Adjust(NEXT);
        Equal(true, studio.Grid);
        Equal(SCENE, studio.Render(PIXEL, PIXEL)[FIRST]);
        studio.Select(PREVIOUS);
        studio.Adjust(NEXT);
        Equal(HUD, studio.Render(PIXEL, PIXEL)[FIRST]);
        studio.Reset();
        _Crop(studio);
        _Camera();
        _Flight();
        var fallback = MenuPreview.Television(_ => TV, true, [])!;
        Equal(true, fallback.Photo!.Clean == null);
        var plain = new PhotoStudio(fallback.Photo) { Tool = PhotoTool.Hud };
        plain.Adjust(PREVIOUS);
        Equal(HUD, plain.Render(PIXEL, PIXEL)[FIRST]);
        plain.Replace(preview.Photo!);
        Equal(SCENE, plain.Render(PIXEL, PIXEL)[FIRST]);
        Equal(true, MenuPreview.Television(_ => TV)!.Photo == null);
    }

    private static void _Camera()
    {
        var pose = new CameraPose();
        var moves = Enum.GetValues<CameraMove>();
        Array.ForEach(moves, move =>
        {
            var notice = MenuPipe.Camera(move);
            Equal(move != CameraMove.None, MenuPipe.CameraCommand(notice));
            Equal(move, MenuPipe.Movement(notice));
        });
        Equal(false, MenuPipe.CameraCommand(MenuPipe.LAUNCHER_TO_GAME_PHOTO));
        Equal(pose, pose.Apply(CameraMove.Up).Apply(CameraMove.Down));
        Equal(pose, pose.Apply(CameraMove.Raise).Apply(CameraMove.Lower));
        Equal(pose, pose.Apply(CameraMove.TurnRight).Apply(CameraMove.TurnLeft));
        Equal(pose, pose.Apply(CameraMove.Right).Apply(CameraMove.Left));
        Equal(pose, pose.Apply(CameraMove.Forward).Apply(CameraMove.Backward));
        Equal(pose, pose.Apply(CameraMove.Narrow).Apply(CameraMove.Widen));
        Equal(HiddenHero.Team, pose.Apply(CameraMove.HidePrevious).Hidden);
        Equal(HiddenHero.Sonic, pose.Apply(CameraMove.HideNext).Hidden);
        Equal(pose, pose.Apply(CameraMove.HidePrevious).Apply(CameraMove.HideNext));
        Equal(pose, pose.Apply(CameraMove.HideNext).Apply(CameraMove.Reset));
        var limit = Enumerable.Range(FIRST, ROW_STEPS).Aggregate(pose, (current, _) => current.Apply(CameraMove.Left));
        Equal(-TRAVEL_METRES, limit.X * CameraPose.DISTANCE);
        Equal(limit, limit.Apply(CameraMove.Left));
        Equal(pose, limit.Apply(CameraMove.Reset));
        _TravelLimit(CameraDelta.MAX_TRAVEL, TRAVEL_METRES);
        _TravelLimit(-CameraDelta.MAX_TRAVEL, -TRAVEL_METRES);
    }

    private static void _TravelLimit(int step, float metres)
    {
        var input = new CameraDelta(step, step, step, FIRST, FIRST, FIRST);
        var limit = Enumerable.Range(FIRST, FLIGHT_STEPS).Aggregate(new CameraPose(),
            (current, _) => current.Apply(CameraMove.Fly, input));
        Equal(metres, limit.X * CameraPose.DISTANCE);
        Equal(metres, limit.Y * CameraPose.DISTANCE);
        Equal(metres, limit.Z * CameraPose.DISTANCE);
        Equal(limit, limit.Apply(CameraMove.Fly, input));
        Equal(new CameraPose(), limit.Apply(CameraMove.Reset));
    }

    private static void _Flight()
    {
        const int full = 30000, rightAngle = 90;
        const float tolerance = .001f;
        var flight = new PhotoFlight();
        flight.Key(SDL_SCANCODE_W, true);
        flight.Key(SDL_SCANCODE_W, false);
        flight.Look(DRAG, -DRAG);
        flight.Wheel(NEXT);
        var tap = flight.Read();
        Equal(CameraDelta.MAX_TRAVEL, tap.Y);
        Equal(true, tap.Yaw > CENTER && tap.Pitch > CENTER);
        Equal(PREVIOUS, tap.Lens);
        Equal(default(CameraDelta), flight.Read());
        flight.Axis(default, SDL_GAMEPAD_AXIS_LEFTY, -full);
        flight.Axis(default, SDL_GAMEPAD_AXIS_RIGHTX, full);
        flight.Axis(default, SDL_GAMEPAD_AXIS_RIGHT_TRIGGER, full);
        var held = flight.Read();
        Equal(held, flight.Read());
        Equal(CameraDelta.MAX_TRAVEL, held.Z);
        var turned = new CameraPose(CENTER, CENTER, FIRST, rightAngle, FIRST, FIRST, HiddenHero.None).Apply(CameraMove.Fly, held);
        Equal(true, Math.Abs(turned.X - (float)CameraDelta.MAX_TRAVEL / CameraDelta.UNITS_PER_STEP) < tolerance && Math.Abs(turned.Y) < tolerance);
        Equal(true, turned.Yaw > rightAngle);
        const int gentle = 11000;
        flight.Axis(default, SDL_GAMEPAD_AXIS_LEFTY, -gentle);
        var fine = flight.Read();
        Equal(true, fine.Y > FIRST && fine.Y < held.Y);
        flight.Axis(default, SDL_GAMEPAD_AXIS_LEFTY, FIRST);
        Equal(FIRST, flight.Read().Y);
        Equal(held, CameraDelta.Decode(held.Encode()));
        flight.Clear();
        Equal(default(CameraDelta), flight.Read());
        Throws<IOException>(() => CameraDelta.Decode([]));
    }

    private static void _Crop(PhotoStudio studio)
    {
        studio.Drag(DRAG, DRAG);
        Equal(CENTER, studio.Edits.PanX);
        Enumerable.Range(FIRST, LIMIT).ToList().ForEach(_ => studio.Adjust(NEXT));
        Equal(PhotoEdits.MAX_ZOOM, studio.Edits.Zoom);
        studio.Drag(-DRAG, DRAG);
        Equal(EDGE, studio.Edits.PanX);
        Equal(-EDGE, studio.Edits.PanY);
        studio.Tool = PhotoTool.Filter;
        studio.Adjust(PREVIOUS);
        Equal(PhotoEdits.COOL, studio.Edits.Filter);
        studio.Hidden = true;
        studio.Reset();
        Equal(new PhotoEdits(), studio.Edits);
        Equal(false, studio.Hidden);
        Equal(false, studio.Hud);
        Equal(false, studio.Grid);
    }
}
