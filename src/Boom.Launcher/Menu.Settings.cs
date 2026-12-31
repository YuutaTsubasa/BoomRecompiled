using SDL;
using static SDL.SDL3;

namespace Boom.Launcher;

internal static unsafe partial class Program
{
    private sealed partial class Menu
    {
        private readonly SettingsShortcut _shortcut = new();

        private bool _resumeAfterChoice;
        private bool _native60 = library.Native60;
        private bool _Native60(int index) => _native60 && Game.All[index].WiiU &&
            (_files[index]?.Version ?? Formats.Wiiu.WiiUContent.BASE_VERSION) == Formats.Wiiu.WiiUContent.BASE_VERSION;

        public LiveOptions LiveSettings(int index)
        {
            var video = _video[index];
            if (!Game.All[index].WiiU) return new(video.Wide, video.Rate, RunSpeed.Off, false);

            var movement = library.Movement;
            var original = _files[index]?.Version == Formats.Wiiu.WiiUContent.BASE_VERSION;
            return new(video.Wide, video.Rate, movement.Hub,
                original && library.KnucklesFix, movement.Stage, _Native60(index));
        }

        public void BeginSettings(MenuPipe.Request request)
        {
            _controls.Reset();
            _layouts[_selected] = request.Mode;
            _displays[_selected] = library.Displays(Game.All[_selected]);
            _message = EMPTY_MESSAGE;
            view.InGame = true;
            view.Coop = request.Coop;
            view.RefreshDisplays();
            view.Open(Page.Settings);
            _resumeAfterChoice = request.Confirm;
            if (!request.Confirm) return;

            view.AskSingle();
        }

        public MenuAction SettingsFrame(GameSession session)
        {
            _action = MenuAction.None;
            EventPump.RunUntil(_EventsDrained);
            if (_action is MenuAction.Quit or MenuAction.Resume) return _action;

            if (view.Page == Page.Games) return MenuAction.Resume;

            view.UpdatePhoto(session);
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
            view.Coop = view.ConfirmSingle = false;
            view.Pause(release: true);
            view.Open(Page.Title);
            return mode;
        }

        private void _ChooseSingle(SDL_Event e, SDL_Scancode key, SDL_GamepadButton button)
        {
            const float outside = -1;
            float x = outside, y = outside;
            if ((SDL_EventType)e.type == SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN && e.button.button == SDL_BUTTON_LEFT)
            {
                _controller = false;
                SDL_ConvertEventToRenderCoordinates(renderer, &e);
                (x, y) = view.Pointer(e.button.x, e.button.y);
            }

            var choice = view.ConfirmInput(key, button, x, y);
            if (choice == SingleChoice.Pending) return;

            if (choice is SingleChoice.Yes or SingleChoice.Remember)
            {
                if (choice == SingleChoice.Remember && !_SaveCoop(ScreenMode.Single)) return;

                _layouts[_selected] = ScreenMode.Single;
            }

            if (!_resumeAfterChoice) return;

            _action = MenuAction.Resume;
        }

        private bool _SaveCoop(ScreenMode mode)
        {
            if (new CoopLayout(library.ControlPath(Game.All[_selected])).Save(mode)) return true;

            _message = SETTINGS_ERROR;
            return false;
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

        private bool _ChangeLayout(Game game, int delta)
        {
            var mode = Library.NextLayout(_layouts[_selected], delta);
            if (view.Coop && mode == ScreenMode.Single)
            {
                view.AskSingle();
                return false;
            }

            if (!view.Coop) library.SaveLayout(game, mode);
            else if (!_SaveCoop(mode)) return false;

            _layouts[_selected] = mode;
            return true;
        }

        private void _ApplyVideo(Game game, MenuAction action, int delta)
        {
            var current = _video[_selected];
            var next = action switch
            {
                MenuAction.Aspect => current with { Wide = !current.Wide },
                MenuAction.TvScale => current with { DoubleTv = !current.DoubleTv },
                MenuAction.ShadowScale => current with { DoubleShadows = !current.DoubleShadows },
                _ => current.ChangeRate(delta)
            };
            library.SaveVideo(game, next);
            _video[_selected] = next;
        }

        private void _ApplySetting(MenuAction action, int delta)
        {
            if (action == MenuAction.Interpolation && _Native60(_selected)) return;

            var game = Game.All[_selected];
            try
            {
                if (action is MenuAction.MainDisplay or MenuAction.TouchDisplay or MenuAction.Swap)
                    _AssignDisplay(game, action, delta);
                else if (action is MenuAction.Aspect or MenuAction.Interpolation or MenuAction.TvScale or MenuAction.ShadowScale)
                    _ApplyVideo(game, action, delta);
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
                else if (!_ChangeLayout(game, delta)) return;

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
