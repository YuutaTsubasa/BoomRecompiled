using System.Diagnostics;
using SDL;
using static SDL.SDL3;

namespace Boom.Launcher;

internal static unsafe partial class Program
{
    private sealed class RunningGame(SDL_Window* window, GameSession session, Picker view, int selected)
    {
        private const int NOT_CANCELLED = -1, WAIT_MS = 12, SHUTDOWN_TIMEOUT_MS = 3000;
        private const int STARTUP_TIMEOUT_MS = 45000;
        private const string SUCCESS_MESSAGE = "", TIMEOUT_MESSAGE = "Game startup timed out. Check play.log.";
        private const int LOADING_DELAY_MS = 100, OPEN_GL_FAILURE = 4;
        private const string GRAPHICS_MESSAGE = "Cannot open an OpenGL 4.5 window. Check play.log.";
        private const string ZINK_MESSAGE = "Zink failed. Set Renderer to Default in Settings.";
        private const string MESA_MESSAGE = "Zink failed. Check MESA_LOADER_DRIVER_OVERRIDE.";
        private const int ATTACH_FAILURE = 5;
        private const string WINDOW_MESSAGE = "Could not attach the game to this window.";
        private const int TIMEOUT = 6;
        private const string EXIT_MESSAGE = "Game exited with code {0}. Check play.log.";

        private readonly Stopwatch _timer = Stopwatch.StartNew();
        private bool _playing;
        private long _cancelledAt = NOT_CANCELLED;
        public string? Result { get; private set; }
        public bool Fullscreen { get; private set; }
        public bool Hidden { get; private set; }

        public bool Finished()
        {
            var process = session.Process;
            if (process.WaitForExit(WAIT_MS))
            {
                Result = _ExitMessage();
                return true;
            }

            if (_ReadyToShow())
            {
                _playing = true;
                view.Pause(release: true);
                if (OperatingSystem.IsLinux()) Hidden = SDL_HideWindow(window);
            }

            EventPump.RunUntil(_EventsDrained);
            if (_playing)
            {
                _SyncFullscreen();
                return false;
            }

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
                process.Kill();
                process.WaitForExit();
                Result = _cancelledAt >= 0 ? SUCCESS_MESSAGE : TIMEOUT_MESSAGE;
                return true;
            }

            if (_timer.ElapsedMilliseconds > LOADING_DELAY_MS) view.Loading(selected, session.AtTitle);
            return false;
        }

        private void _SyncFullscreen()
        {
            var requested = session.Fullscreen;
            if (requested == Fullscreen || !SDL_SetWindowFullscreen(window, requested)) return;

            Fullscreen = requested;
        }

        private bool _ReadyToShow() => !_playing && _cancelledAt < 0 && session.Playing;

        private bool _TimedOut() => _timer.ElapsedMilliseconds > STARTUP_TIMEOUT_MS ||
            _cancelledAt >= 0 && _timer.ElapsedMilliseconds - _cancelledAt > SHUTDOWN_TIMEOUT_MS;

        private bool _EventsDrained()
        {
            SDL_Event e;
            if (!SDL_PollEvent(&e)) return true;

            var type = (SDL_EventType)e.type;
            if (type == SDL_EventType.SDL_EVENT_GAMEPAD_ADDED) SDL_OpenGamepad(e.gdevice.which);
            if (type == SDL_EventType.SDL_EVENT_QUIT ||
                !_playing && type == SDL_EventType.SDL_EVENT_KEY_DOWN && e.key.scancode == SDL_Scancode.SDL_SCANCODE_ESCAPE ||
                !_playing && type == SDL_EventType.SDL_EVENT_GAMEPAD_BUTTON_DOWN && (SDL_GamepadButton)e.gbutton.button == SDL_GamepadButton.SDL_GAMEPAD_BUTTON_SOUTH)
            {
                if (_cancelledAt < 0) _cancelledAt = _timer.ElapsedMilliseconds;
                session.Cancel();
            }

            return false;
        }

        private string? _ExitMessage()
        {
            var process = session.Process;
            if (_cancelledAt >= 0) return SUCCESS_MESSAGE;

            if (session.NeedsActivation) return null;

            return process.ExitCode switch
            {
                0 => SUCCESS_MESSAGE,
                OPEN_GL_FAILURE when Library.RequestsZink(process.StartInfo) => Library.InheritsZink ? MESA_MESSAGE : ZINK_MESSAGE,
                OPEN_GL_FAILURE => GRAPHICS_MESSAGE,
                ATTACH_FAILURE => WINDOW_MESSAGE,
                TIMEOUT => TIMEOUT_MESSAGE,
                _ => string.Format(EXIT_MESSAGE, process.ExitCode)
            };
        }
    }
}
