using System.Diagnostics;
using SDL;
using static SDL.SDL3;

namespace Boom.Launcher;

internal static unsafe partial class Program
{
    private sealed partial class RunningGame(Menu menu, SDL_Window* window, GameSession session, Picker view, int selected)
    {
        private const int NOT_CANCELLED = -1, WAIT_MS = 12, PHOTO_WAIT_MS = 4, SHUTDOWN_TIMEOUT_MS = 3000;
        private const string SUCCESS_MESSAGE = "", TIMEOUT_MESSAGE = "Game startup timed out. Check play.log.";
        private const int LOADING_DELAY_MS = 100, GRAPHICS_FAILURE = 4;
        private const string GRAPHICS_MESSAGE = "Cannot open an OpenGL 4.5 window. Check play.log.";
        private const string MAC_MESSAGE = "MoltenVK failed. Check Homebrew dependencies and play.log.";
        private const string VULKAN_MESSAGE = "Vulkan failed. Check play.log or select OpenGL in Settings.";
        private const string ZINK_MESSAGE = "Zink failed. Set Renderer to Default in Settings.";
        private const string MESA_MESSAGE = "Zink failed. Check MESA_LOADER_DRIVER_OVERRIDE.";
        private const int ATTACH_FAILURE = 5;
        private const string WINDOW_MESSAGE = "Could not attach the game to this window.";
        private const int TIMEOUT = 6, NO_EXTENSION = 0;
        private const string LAN_FAILURE = "LAN connection failed. Check your network and try a new invitation.";
        private const string LAN_COPIED = "LAN invitation copied. Send it privately to one friend within two minutes.";
        private const string LAN_CONNECTED = "LAN connected";
        private const string EXIT_MESSAGE = "Game exited with code {0}. Check play.log.";

        private readonly Stopwatch _timer = Stopwatch.StartNew();
        private readonly MenuPipe.MouseCaption _mouse = new();
        private bool _playing;
        private string _caption = TITLE;
        private long _cancelledAt = NOT_CANCELLED;
        public string? Result { get; private set; }
        private bool _dual;
        public bool Hidden { get; private set; }

        public bool Finished()
        {
            var process = session.Process;
            if (process.WaitForExit(view.TakingPhoto ? PHOTO_WAIT_MS : WAIT_MS))
            {
                Result = _ExitMessage();
                if (Result == SUCCESS_MESSAGE && _linkError != null) Result = _linkError;
                return true;
            }

            if (_ReadyToShow())
            {
                _playing = true;
                _ConfigureLink();
                view.Pause(release: true);
                if (MenuPipe.UseForLauncher)
                {
                    Hidden = SDL_HideWindow(window);
                    session.WindowMode(menu.Fullscreen);
                }
            }

            if (_playing && session.TakeToggle()) _ToggleWindow();

            if (_playing && _cancelledAt < 0 && session.SettingsRequested(out var request))
            {
                _Settings(request);
                return false;
            }

            EventPump.RunUntil(_EventsDrained);
            if (_playing)
            {
                _CheckLink();
                session.TakeIcon()?.Apply(window);
                _UpdateCaption();
                _SyncFullscreen();
                return false;
            }

            return _Startup();
        }

        private void _UpdateCaption()
        {
            const string status = "{0}  |  {1}";
            var signal = session.TakeLan();
            var rate = session.TakeRate();
            if (signal == null && rate < 0) return;

            if (signal != null) _caption = string.Format(status, TITLE, signal == MenuPipe.Notice.LanCopied ? LAN_COPIED : LAN_CONNECTED);
            session.UpdateMouse(_mouse);
            var caption = rate < 0 ? _caption : MenuPipe.WithRate(_caption, rate);
            SDL_SetWindowTitle(window, _mouse.Apply(caption, Environment.TickCount64));
        }

        private void _Settings(MenuPipe.Request request)
        {
            if (!view.InGame)
            {
                menu.BeginSettings(request);
                view.SetPreview(selected, session.TakePreview());
                if (Hidden) SDL_ShowWindow(window);
                SDL_RaiseWindow(window);
                _FlushInput();
            }

            var action = menu.SettingsFrame(session);
            if (action == MenuAction.None) return;

            var layout = menu.EndSettings();
            if (action == MenuAction.Quit)
            {
                _cancelledAt = _timer.ElapsedMilliseconds;
                session.Cancel();
            }
            else
            {
                if (Hidden) SDL_HideWindow(window);
                session.WindowMode(menu.Fullscreen);
                _ConfigureLink();
                session.Resume(layout, menu.LiveSettings(selected));
            }
        }

        private bool _Startup()
        {
            if (session.NeedsActivation && _cancelledAt < 0)
            {
                if (session.Expired) return true;

                if (session.Parked)
                {
                    view.Pause();
                    return !session.Activate();
                }
            }

            if (_TimedOut())
            {
                session.Terminate();
                Result = _cancelledAt >= 0 ? SUCCESS_MESSAGE : TIMEOUT_MESSAGE;
                return true;
            }

            if (_timer.ElapsedMilliseconds > LOADING_DELAY_MS) view.Loading(selected, session.AtTitle);
            return false;
        }

        private SDL_Point? _originalPosition;

        private void _PlaceHost()
        {
            if (!session.Process.StartInfo.Environment.TryGetValue(DisplayPair.SETTINGS, out var path)) return;

            var pair = DisplayPair.Load(path);
            var ids = DisplayList.Read();
            var current = DisplayList.Number(ids, SDL_GetDisplayForWindow(window));
            var active = pair.Resolve(ids.Length, current);
            if (active == default || current == active.Main || current == active.Touch) return;

            int x, y;
            if (!SDL_GetWindowPosition(window, &x, &y)) return;

            _originalPosition = new SDL_Point { x = x, y = y };
            DisplayList.Center(window, DisplayList.Id(ids, active.Main));
        }

        public void RestoreWindow()
        {
            SDL_SetWindowTitle(window, TITLE);
            WindowIcon.LAUNCHER.Apply(window);
            _RestorePosition();
            menu.ApplyFullscreen(menu.Fullscreen);
        }

        private void _RestorePosition()
        {
            _dual = false;
            if (_originalPosition is not { } point) return;

            menu.ApplyFullscreen(false);

            SDL_SetWindowPosition(window, point.x, point.y);
            _originalPosition = null;
        }

        private void _ToggleWindow()
        {
            if (session.Separate || session.Fullscreen) return;

            menu.ToggleMode();
            session.WindowMode(menu.Fullscreen);
        }

        private void _SyncFullscreen()
        {
            if (MenuPipe.UseForLauncher) return;

            if (session.Fullscreen)
            {
                if (_dual)
                {
                    menu.ApplyFullscreen(true);
                    return;
                }

                menu.ApplyFullscreen(false);
                _PlaceHost();
                _dual = menu.ApplyFullscreen(true);
                if (!_dual) _RestorePosition();
                return;
            }

            if (_dual) _RestorePosition();
            menu.ApplyFullscreen(!session.Separate && menu.Fullscreen);
        }

        private bool _ReadyToShow() => !_playing && _cancelledAt < 0 && session.Playing;

        private bool _TimedOut() => _timer.ElapsedMilliseconds > MenuPipe.StartupTimeoutMs + (session.Lan ? Wiiu.LanRoom.CONNECT_MS : NO_EXTENSION) ||
            _cancelledAt >= 0 && _timer.ElapsedMilliseconds - _cancelledAt > SHUTDOWN_TIMEOUT_MS;

        private readonly ControlEvents _controls = new();
        private bool _EventsDrained()
        {
            SDL_Event e;
            if (!SDL_PollEvent(&e)) return true;

            var type = (SDL_EventType)e.type;
            if (type == SDL_EventType.SDL_EVENT_KEY_DOWN && !e.key.repeat) _Shortcut(e.key.scancode);
            view.ObserveDevice(e);
            var action = type == SDL_EventType.SDL_EVENT_KEY_DOWN
                ? view.MenuControls.Keyboard(e.key.scancode)
                : view.MenuControls.Controller(_controls.Press(e));
            if (type == SDL_EventType.SDL_EVENT_QUIT || !_playing && action is ControlId.Back or ControlId.AltBack)
            {
                if (_cancelledAt < 0) _cancelledAt = _timer.ElapsedMilliseconds;
                session.Cancel();
            }

            return false;
        }

        private void _Shortcut(SDL_Scancode key)
        {
            if (key == SDL_Scancode.SDL_SCANCODE_F11) _ToggleWindow();
            if (!_playing || !OperatingSystem.IsWindows() || !Game.All[selected].WiiU) return;

            if (key == SDL_Scancode.SDL_SCANCODE_F7) session.ToggleMouse();
            else if (key == SDL_Scancode.SDL_SCANCODE_F8) session.TakePhoto();
        }

        private string? _ExitMessage()
        {
            var process = session.Process;
            if (_cancelledAt >= 0) return SUCCESS_MESSAGE;

            if (session.NeedsActivation) return null;

            return process.ExitCode switch
            {
                0 => SUCCESS_MESSAGE,
                GRAPHICS_FAILURE when Library.RequiresVulkan => MAC_MESSAGE,
                GRAPHICS_FAILURE when Library.RequestsVulkan(process.StartInfo) => VULKAN_MESSAGE,
                GRAPHICS_FAILURE when Library.RequestsZink(process.StartInfo) => Library.InheritsZink ? MESA_MESSAGE : ZINK_MESSAGE,
                GRAPHICS_FAILURE => GRAPHICS_MESSAGE,
                ATTACH_FAILURE => WINDOW_MESSAGE,
                TIMEOUT => TIMEOUT_MESSAGE,
                Wiiu.LanRoom.FAILURE when session.Lan => LAN_FAILURE,
                _ => string.Format(EXIT_MESSAGE, process.ExitCode)
            };
        }
    }
}
