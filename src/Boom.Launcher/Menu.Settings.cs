namespace Boom.Launcher;

internal static unsafe partial class Program
{
    private sealed partial class Menu
    {
        private readonly SettingsShortcut _shortcut = new();

        public void BeginSettings(ScreenMode current)
        {
            _controls.Reset();
            _layouts[_selected] = current;
            _displays[_selected] = library.Displays(Game.All[_selected]);
            _message = EMPTY_MESSAGE;
            view.InGame = true;
            view.RefreshDisplays();
            view.Open(Page.Settings);
        }

        public MenuAction SettingsFrame()
        {
            _action = MenuAction.None;
            EventPump.RunUntil(_EventsDrained);
            if (_action is MenuAction.Quit or MenuAction.Resume) return _action;

            if (view.Page == Page.Games) return MenuAction.Resume;

            _Draw();
            return MenuAction.None;
        }

        public ScreenMode EndSettings()
        {
            var mode = _layouts[_selected];
            if (!view.InGame) return mode;

            _shortcut.Reset();
            view.CloseControls();
            _layouts[_selected] = library.Layout(Game.All[_selected]);
            view.InGame = view.ConfirmLeave = false;
            view.Pause(release: true);
            view.Open(Page.Title);
            return mode;
        }

        private bool _LeaveGame()
        {
            if (_action == MenuAction.Bind)
            {
                if (view.ConfirmLeave) { _action = MenuAction.Quit; return true; }

                view.ConfirmLeave = true;
                _action = MenuAction.None;
            }
            else view.ConfirmLeave = false;
            return view.Page == Page.Games;
        }
    }
}
