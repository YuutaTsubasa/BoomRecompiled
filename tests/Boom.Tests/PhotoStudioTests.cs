using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class PhotoStudioTests
{
    private const uint SCENE = 0xFF162635, HUD = 0xFF243444;
    private const int FIRST = 0, PIXEL = 1, PREVIOUS = -1, NEXT = 1, LIMIT = 50;
    private const float CENTER = 0, EDGE = 1, DRAG = 10;
    private static readonly (uint[], int, int) TV = ([HUD], PIXEL, PIXEL);

    internal static void Run()
    {
        var preview = MenuPreview.Television(pad => pad ? null : TV, true, [SCENE])!;
        var studio = new PhotoStudio(preview.Photo!);
        Equal(SCENE, studio.Render(PIXEL, PIXEL)[FIRST]);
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
        var limit = Enumerable.Range(FIRST, LIMIT).Aggregate(pose, (current, _) => current.Apply(CameraMove.Left));
        Equal(limit, limit.Apply(CameraMove.Left));
        Equal(pose, limit.Apply(CameraMove.Reset));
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
