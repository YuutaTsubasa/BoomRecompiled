using SDL;
using static SDL.SDL3;
using static SDL.SDL_Scancode;

namespace Boom.Launcher;

internal static unsafe partial class Program
{
    private sealed partial class Menu
    {
        private const ulong UPDATE_IDLE_MS = 1500;
        private const string BROWSER_ERROR = "Could not open the browser. Visit BoomRecompiled Releases on GitHub.";
        private readonly CancellationTokenSource _updateStop = new();
        private Task<Version?>? _updateCheck;
        private bool _updateDone;
        private ulong _lastAction = SDL_GetTicks();

        private void _ObserveActivity(SDL_EventType type)
        {
            if (_updateDone || type is not (SDL_EventType.SDL_EVENT_MOUSE_MOTION or SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN or
                SDL_EventType.SDL_EVENT_GAMEPAD_BUTTON_DOWN or SDL_EventType.SDL_EVENT_KEY_DOWN or SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED)) return;

            _lastAction = SDL_GetTicks();
        }

        private void _PollUpdate()
        {
            if (_updateDone || shot != null || view.InGame || view.Page != Page.Games) return;

            if (_updateCheck == null)
            {
                var token = _updateStop.Token;
                _updateCheck = Task.Run(() => ReleaseCheck.CheckAsync(LauncherVersion.Current, token), token);
                return;
            }

            if (!_updateCheck.IsCompleted || !_CanNotify()) return;

            if (!_updateCheck.IsCompletedSuccessfully)
            {
                _ = _updateCheck.Exception;
                _updateDone = true;
                return;
            }

            _updateDone = true;
            view.UpdateVersion = _updateCheck.Result;
        }

        private bool _CanNotify() => !Transferring && view.Prompt == null && view.Editor == null &&
            _build.Index == null && _pending.Count == 0 && string.IsNullOrEmpty(_message) &&
            _action == MenuAction.None && SDL_GetTicks() - _lastAction >= UPDATE_IDLE_MS;

        private bool _HandleUpdate(SDL_Event e, Version version)
        {
            if (_UpdateChoice(e) is not { } open) return false;

            view.UpdateVersion = null;
            if (open && !SDL_OpenURL(ReleaseCheck.ReleaseUrl(version))) _message = BROWSER_ERROR;
            return true;
        }

        private bool? _UpdateChoice(SDL_Event e)
        {
            var type = (SDL_EventType)e.type;
            if (type == SDL_EventType.SDL_EVENT_MOUSE_MOTION) return null;

            if (type == SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN)
            {
                SDL_ConvertEventToRenderCoordinates(renderer, &e);
                return e.button.button == SDL_BUTTON_LEFT ? view.UpdateAt(e.button.x, e.button.y) : null;
            }

            switch (_Key(e, false))
            {
                case SDL_SCANCODE_LEFT or SDL_SCANCODE_UP: view.ViewNotes = true; break;
                case SDL_SCANCODE_RIGHT or SDL_SCANCODE_DOWN: view.ViewNotes = false; break;
                case SDL_SCANCODE_RETURN: return view.ViewNotes;
                case SDL_SCANCODE_AC_BACK or SDL_SCANCODE_ESCAPE: return false;
            }

            return null;
        }
    }
}
