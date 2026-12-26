using SDL;
using static SDL.SDL3;

namespace Boom.Launcher;

internal static unsafe partial class Program
{
    private sealed partial class Menu(SDL_Window* window, SDL_Renderer* renderer, nint parent, string root,
        Library library, Picker view, Preloads preloads, string? shot, string message) : IDisposable
    {
        private const int SCALE_COUNT = 4;
        private const string SETTINGS_ERROR = "Cannot save display settings.", IMAGE_DIRECTORY = "__ROMs__";
        private const string IMAGE_ERROR = "Cannot open the game. Check the image, keys and file permissions.";
        private const string EMPTY_MESSAGE = "", INCOMPLETE = "Game build incomplete. See START-HERE.txt.";
        private const string FAILURE_SEPARATOR = " - ";
        private const int FRAME_DELAY_MS = 6;

        private readonly GameFiles?[] _files = Game.All.Select(library.Load).ToArray();
        private readonly ScreenMode[] _layouts = Game.All.Select(library.Layout).ToArray();
        private readonly DisplayPair[] _displays = Game.All.Select(library.Displays).ToArray();
        private readonly int[] _scales = Game.All.Select(library.Resolution).ToArray();
        private readonly GameRenderer[] _renderers = Game.All.Select(library.Renderer).ToArray();
        private int _selected;
        private string _message = message;
        private bool _controller;
        private readonly ControlEvents _controls = new();
        private bool _suspended;
        private MenuAction _action;
        private readonly LocalBuild _build = new();
        private readonly Queue<int> _pending = new();

        public void Dispose()
        {
            _build.Dispose();
#if BOOM_PORTABLE
            _export?.Dispose();
#endif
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
            if (!MobileHost.Active && shot == null && library.Fullscreen) _SetMode(true);
        }

        internal void ToggleMode() => _SetMode(!Fullscreen, save: true);

        private void _SetMode(bool enabled, bool save = false)
        {
            if (!ApplyFullscreen(enabled))
            {
                _message = "Cannot change window mode.";
                return;
            }

            view.Fullscreen = enabled;
            if (!save) return;

            try { library.SaveFullscreen(enabled); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _message = SETTINGS_ERROR; }
        }

        public void LoadPreviews() => Array.ForEach(Game.Indices, i =>
        {
            if (_files[i] == null) return;

            view.NeedsBuild[i] = !MobileHost.Active && !library.HasBuild(Game.All[i]);
            view.LoadPreview(i, library.Preview(Game.All[i]));
        });

        public bool Frame()
        {
            _PollBuild();
            _PollAndroid();
#if BOOM_PORTABLE
            _PollExport();
#endif
            _action = MenuAction.None;
            EventPump.RunUntil(_EventsDrained);
            if (_action == MenuAction.Quit) return true;

#if BOOM_PORTABLE
            if (_action == MenuAction.Export) _BeginExport();
#endif
            if (_action is MenuAction.Play or MenuAction.Bind) _OpenGame(_action == MenuAction.Bind);
            if (PendingGame != null) return true;

            if (_suspended)
            {
                SDL_Delay(FRAME_DELAY_MS);
                return false;
            }

            _Draw();
            if (shot != null) return true;

            if (!_exporting && _importIndex == null && _build.Index == null && _pending.Count == 0 && view.Page is (Page.Games or Page.Title)) preloads.Update(_files, _selected);
            SDL_Delay(FRAME_DELAY_MS);
            return false;
        }

        private void _PollBuild()
        {
            if (_build.Index is not { } index)
            {
                _NextBuild();
                return;
            }

            view.BuildStage = _build.Stage;
            if (!_build.Finished(out var error)) return;

            view.BuildIndex = null;
            if (error != null || !library.HasBuild(Game.All[index]))
            {
                _message = Game.All[index].Name + FAILURE_SEPARATOR + (error ?? INCOMPLETE);
                return;
            }

            _Built(index);
        }

        private void _NextBuild()
        {
            if (!_pending.TryDequeue(out var index)) return;

            view.Queued[index] = false;
            try
            {
                _build.Start(index, _files[index]!);
                view.BuildIndex = index;
                view.BuildStage = _build.Stage;
            }
            catch (InvalidOperationException ex) { _message = ex.Message; }
        }

        private void _Built(int index)
        {
            view.NeedsBuild[index] = false;
            preloads.Reset(index);
            view.Rebind(index);
        }

        private void _Prepare(Game game)
        {
            if (library.HasBuild(game))
            {
                _Built(_selected);
                return;
            }

            view.NeedsBuild[_selected] = true;
            view.Queued[_selected] = true;
            _pending.Enqueue(_selected);
        }

        private void _Draw()
        {
            view.Dual = _layouts[_selected] == ScreenMode.DualFullscreen;
            view.Displays = _displays[_selected];
            view.Draw(_files, _selected, _controller, _message, shot, _layouts[_selected], _scales[_selected], _renderers[_selected]);
        }

        private bool _EventsDrained()
        {
            SDL_Event e;
            if (!SDL_PollEvent(&e)) return true;

            if ((SDL_EventType)e.type == SDL_EventType.SDL_EVENT_QUIT)
            {
                _action = MenuAction.Quit;
                return true;
            }

            if (MobileHost.Active && _Suspended((SDL_EventType)e.type)) return false;

            view.Dual = _layouts[_selected] == ScreenMode.DualFullscreen;
            bool released = false;
            if (view.Editor == null && view.InGame && _shortcut.Handle(e, false, out released))
            {
                _action = MenuAction.Resume;
                return true;
            }

            if (Transferring) return false;

            var key = _Key(e, released);
            return _Navigate(key);
        }

        private bool _Navigate(SDL_Scancode key)
        {
            if (key == SDL_Scancode.SDL_SCANCODE_F6 && !MobileHost.Active && !view.ConfirmLeave)
            {
                view.Open(Page.Settings);
                view.OpenControls(_selected);
                _message = EMPTY_MESSAGE;
                _shortcut.Reset();
                return false;
            }

            if (view.InGame && view.Page == Page.Games) return true;

            if (key == SDL_Scancode.SDL_SCANCODE_UNKNOWN) return false;

            _message = EMPTY_MESSAGE;
            _action = view.Navigate(key, ref _selected, out int delta);
            if (_action == MenuAction.WindowMode)
            {
                ToggleMode();
                return false;
            }

            if (view.InGame && _LeaveGame()) return true;

            if (_action is MenuAction.Scale or MenuAction.Layout or MenuAction.Renderer or
                MenuAction.MainDisplay or MenuAction.TouchDisplay or MenuAction.Swap) _ApplySetting(_action, delta);

            return _action is MenuAction.Quit or MenuAction.Play or MenuAction.Bind or MenuAction.Export;
        }

        private bool _Suspended(SDL_EventType type)
        {
            if (type == SDL_EventType.SDL_EVENT_WILL_ENTER_BACKGROUND)
            {
                if (!_suspended) view.Pause(release: true);
                _suspended = true;
            }
            else if (_suspended && (type is SDL_EventType.SDL_EVENT_DID_ENTER_FOREGROUND or SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED))
            {
                _suspended = false;
                view.RefreshDisplays();
                LoadPreviews();
            }

            return _suspended;
        }

        private static bool _AltF4(SDL_KeyboardEvent key) => key.scancode == SDL_Scancode.SDL_SCANCODE_F4 &&
            (key.mod.HasFlag(SDL_Keymod.SDL_KMOD_LALT) || key.mod.HasFlag(SDL_Keymod.SDL_KMOD_RALT));

        private SDL_GamepadButton _Press(SDL_Event e, bool released)
        {
            if (view.InGame && view.Editor == null &&
                (SDL_EventType)e.type is SDL_EventType.SDL_EVENT_GAMEPAD_BUTTON_DOWN or SDL_EventType.SDL_EVENT_GAMEPAD_BUTTON_UP &&
                (SDL_GamepadButton)e.gbutton.button is SDL_GamepadButton.SDL_GAMEPAD_BUTTON_LEFT_STICK or SDL_GamepadButton.SDL_GAMEPAD_BUTTON_RIGHT_STICK)
                return released
                    ? (SDL_GamepadButton)e.gbutton.button : SDL_GamepadButton.SDL_GAMEPAD_BUTTON_INVALID;

            return _controls.Press(e);
        }

        private SDL_Scancode _Key(SDL_Event e, bool released)
        {
            var type = (SDL_EventType)e.type;
            if (type is SDL_EventType.SDL_EVENT_DISPLAY_ADDED or SDL_EventType.SDL_EVENT_DISPLAY_REMOVED or
                SDL_EventType.SDL_EVENT_DISPLAY_CURRENT_MODE_CHANGED) view.RefreshDisplays();
            if (type == SDL_EventType.SDL_EVENT_GAMEPAD_ADDED) SDL_OpenGamepad(e.gdevice.which);
            if (type is SDL_EventType.SDL_EVENT_GAMEPAD_ADDED or SDL_EventType.SDL_EVENT_GAMEPAD_REMAPPED)
                view.Prompts.Connect(e.gdevice.which, SDL_GetGamepadTypeForID(e.gdevice.which));
            if (type == SDL_EventType.SDL_EVENT_GAMEPAD_REMOVED)
                view.Prompts.Disconnect(e.gdevice.which);
            const SDL_Scancode none = SDL_Scancode.SDL_SCANCODE_UNKNOWN;
            var key = none;
            var button = _Press(e, released);
            if (type == SDL_EventType.SDL_EVENT_KEY_DOWN && !e.key.repeat)
            {
                _controller = false;
                if (!_AltF4(e.key)) key = e.key.scancode;
            }

            if (button != SDL_GamepadButton.SDL_GAMEPAD_BUTTON_INVALID)
            {
                _controller = true;
                var device = type == SDL_EventType.SDL_EVENT_GAMEPAD_AXIS_MOTION ? e.gaxis.which : e.gbutton.which;
                view.Prompts.Connect(device, SDL_GetGamepadTypeForID(device));
                view.Prompts.Activate(device);
            }
            if (key == SDL_Scancode.SDL_SCANCODE_F11) return key;

            if (view.Editor is { } editor)
            {
                _EditControls(editor, e, key, button);
                return none;
            }

            if (key is SDL_Scancode.SDL_SCANCODE_F6 or SDL_Scancode.SDL_SCANCODE_AC_BACK) return key;

            if (key != none) return ControlMap.Navigation(view.MenuControls.Keyboard(key));

            if (button != SDL_GamepadButton.SDL_GAMEPAD_BUTTON_INVALID)
                return ControlMap.Navigation(view.MenuControls.Controller(button));

            return _Pointer(e, type);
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
                    var mode = Library.NextLayout(game, _renderers[_selected], _layouts[_selected], delta);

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

        private void _OpenGame(bool replace)
        {
            if (_build.Index == _selected || view.Queued[_selected]) return;

            var game = Game.All[_selected];
            try
            {
                var current = _files[_selected];
                if (!replace && current != null)
                {
                    try { current.Validate(game); }
                    catch { preloads.Reset(_selected); _files[_selected] = null; view.Open(Page.Games); throw; }
                }

                if (replace || current == null) _BindGame(game, replace);
                else if (view.NeedsBuild[_selected]) _Prepare(game);
                else if (view.Page == Page.Games) view.Open(Page.Title);
                else _StartGame(game, current);
            }
            catch (Exception ex)
            {
                _message = ex is InvalidDataException or InvalidOperationException ? ex.Message :
                    IMAGE_ERROR;
            }
        }

        private void _BindGame(Game game, bool replace)
        {
            if (AndroidHost.HasPicker && (replace || !library.HasBuild(game)))
            {
                _PickAndroid(game);
                return;
            }

            view.Pause();
            var current = MobileHost.Active ? library.Import(game) : _ChooseFiles(window, game, Path.Combine(root, IMAGE_DIRECTORY));
            if (current == null) return;

            _AcceptFiles(game, current);
        }

        private void _AcceptFiles(Game game, GameFiles current)
        {
            library.Bind(game, current);
            preloads.Reset(_selected);
            _files[_selected] = current;
            view.Rebind(_selected);
            if (MobileHost.Active) view.LoadPreview(_selected, library.Preview(game));
            view.Open(Page.Games);
            if (MobileHost.Active) return;

            if (!LocalBuild.Available)
            {
                view.NeedsBuild[_selected] = !library.HasBuild(game);
                return;
            }

            _Prepare(game);
        }

        private void _StartGame(Game game, GameFiles current)
        {
            var info = library.Start(game, current);
            if (MobileHost.Active)
            {
                if (MobileHost.Ios) QueueGame(info);
                view.Loading(_selected, false);
                view.Pause(release: true);
                if (MobileHost.Ios) return;

                _suspended = AndroidHost.Launch(game, info);
                if (!_suspended) _message = STARTUP_ERROR;
                view.Open(Page.Games);
                return;
            }

            _message = _Launch(this, window, parent, view, _selected, info, preloads.Take(_selected));
            _controls.Reset();
            _displays[_selected] = library.Displays(game);
            view.RefreshDisplays();
            view.Open(Page.Games);
            view.LoadPreview(_selected, library.Preview(game));
        }
    }
}
