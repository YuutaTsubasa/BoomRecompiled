namespace Boom.Wiiu;

internal static unsafe partial class Display
{
    private static void _PhotoInput()
    {
        var move = GameOverlay.TakeMove();
        if (!GameOverlay.InSettings)
        {
            PhotoCamera.Finish();
            return;
        }

        if (move == Launcher.CameraMove.None) return;

        Launcher.MenuPreview? preview = null;
        if (PhotoCamera.Move(move, MenuStartup.Settings?.Flight ?? default))
        {
            MenuStartup.PauseGame(false);
            try { preview = _Snapshot(); }
            finally { MenuStartup.PauseGame(true); }
        }

        MenuStartup.Settings?.Send(Launcher.MenuPipe.Notice.Ready, preview ?? new(Launcher.MenuPreview.TV));
    }
}
