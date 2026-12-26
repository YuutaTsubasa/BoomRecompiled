using static SDL.SDL3;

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

        internal bool Fullscreen => view.Fullscreen;
        private bool _appliedFullscreen;
        internal bool ApplyFullscreen(bool enabled)
        {
            if (_appliedFullscreen == enabled) return true;

            if (!SDL_SetWindowFullscreen(window, enabled)) return false;

            _appliedFullscreen = enabled;
            return true;
        }

        internal void RestoreMode()
        {
            if (MobileHost.Active || shot != null || !library.Fullscreen) return;

            _SetMode(true);
        }

        internal void ToggleMode() => _SetMode(!Fullscreen, save: true);

        private void _SetMode(bool enabled, bool save = false)
        {
            if (!ApplyFullscreen(enabled))
            {
                const string failure = "Cannot change window mode.";
                _message = failure;
                return;
            }

            view.Fullscreen = enabled;
            if (!save) return;

            try { library.SaveFullscreen(enabled); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _message = SETTINGS_ERROR; }
        }

        private void _AssignDisplay(Game game, MenuAction action, int delta)
        {
            var ids = DisplayList.Read();
            var current = _displays[_selected];
            var next = action == MenuAction.Swap
                ? current.Swap(ids.Length, DisplayList.Number(ids, SDL_GetDisplayForWindow(window)))
                : current.Adjust(action == MenuAction.TouchDisplay, delta, ids.Length);
            library.SaveDisplays(game, next);
            _displays[_selected] = next;
        }

        private void _ApplySetting(MenuAction action, int delta)
        {
            var game = Game.All[_selected];
            try
            {
                if (action is MenuAction.MainDisplay or MenuAction.TouchDisplay or MenuAction.Swap)
                    _AssignDisplay(game, action, delta);
                else if (action is MenuAction.Aspect or MenuAction.Interpolation)
                {
                    var current = _video[_selected];
                    var next = action == MenuAction.Aspect ? current with { Wide = !current.Wide } : current.ChangeRate(delta);
                    library.SaveVideo(game, next);
                    _video[_selected] = next;
                }
                else if (action == MenuAction.Renderer)
                {
                    var next = _renderers[_selected] == GameRenderer.Default ? Library.Alternative : GameRenderer.Default;
                    library.SaveRenderer(game, next);
                    _renderers[_selected] = next;
                }
                else if (action == MenuAction.Scale)
                {
                    int scale = (_scales[_selected] - 1 + delta + SCALE_COUNT) % SCALE_COUNT + 1;
                    library.SaveResolution(game, scale);
                    _scales[_selected] = scale;
                }
                else
                {
                    var mode = Library.NextLayout(_layouts[_selected], delta);

                    library.SaveLayout(game, mode);
                    _layouts[_selected] = mode;
                }

                preloads.Reset(_selected);
            }
            catch (InvalidOperationException ex) { _message = ex.Message; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BadImageFormatException)
            {
                _message = SETTINGS_ERROR;
            }
        }
    }
}
