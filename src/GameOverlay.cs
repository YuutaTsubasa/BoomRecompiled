using SDL;
using Boom.Launcher;
using static SDL.SDL3;
using static SDL.SDL_Scancode;
using static SDL.SDL_GamepadButton;
using static SDL.SDL_EventType;

namespace Boom;

internal static unsafe class GameOverlay
{
    private static readonly SettingsShortcut SHORTCUT = new();
    private static bool _draining, _requested;
    private static bool Available => MenuStartup.Settings != null;
    private static bool _open;

    internal static bool Stick(SDL_Gamepad* pad, bool left) =>
        Available ? SHORTCUT.Pressed(SDL_GetGamepadID(pad), left, SDL_GetTicks()) :
        SDL_GetGamepadButton(pad, left ? SDL_GAMEPAD_BUTTON_LEFT_STICK : SDL_GAMEPAD_BUTTON_RIGHT_STICK);

    internal static bool Handle(SDL_Event e, out bool expand)
    {
        var type = (SDL_EventType)e.type;
        if (!Available)
        {
            expand = type == SDL_EVENT_GAMEPAD_BUTTON_DOWN && (SDL_GamepadButton)e.gbutton.button == SDL_GAMEPAD_BUTTON_RIGHT_STICK;
            return false;
        }

        if (!_open && type == SDL_EVENT_KEY_DOWN && !e.key.repeat && e.key.scancode == SDL_SCANCODE_F11)
        {
            expand = false;
            if (!TouchWindow.Visible) MenuStartup.Settings!.Send(MenuPipe.Notice.ToggleWindow);
            return true;
        }

        if (SHORTCUT.Handle(e, _open || _draining, out expand) && !_open && !_draining) _requested = true;
        return (_open || _requested || _draining) && type is SDL_EVENT_KEY_DOWN or SDL_EVENT_MOUSE_BUTTON_DOWN;
    }

    internal static bool Capture(SDL_Window* window, List<nint> pads, ScreenMode current, Action<ScreenMode> apply)
    {
        if (_requested)
        {
            _requested = false;
            SHORTCUT.Reset();
            MenuStartup.PauseGame(true);
            _open = SDL_HideWindow(window) && MenuStartup.Request(current);
            if (!_open) _Restore(window);
        }

        if (_open)
        {
            if (!MenuStartup.Resumed(out var mode)) return true;

            TouchWindow.ReloadDisplays();
            if (mode != current) apply(mode);
            _Restore(window);
        }

        if (!_draining) return false;

        _draining = _Held(pads);
        if (!_draining) SHORTCUT.Reset();
        return true;
    }

    private static void _Restore(SDL_Window* window)
    {
        _open = false;
        _draining = true;
        SHORTCUT.Reset();
        SDL_ShowWindow(window);
        SDL_RaiseWindow(window);
        MenuStartup.PauseGame(false);
        MenuStartup.FitWindow();
    }

    private static bool _Held(List<nint> pads)
    {
        int count;
        var keys = SDL_GetKeyboardState(&count);
        bool K(SDL_Scancode code) => keys[(int)code];
        if (K(SDL_SCANCODE_X) || K(SDL_SCANCODE_Z) || K(SDL_SCANCODE_RETURN) || K(SDL_SCANCODE_ESCAPE) || K(SDL_SCANCODE_UP) ||
            K(SDL_SCANCODE_DOWN) || K(SDL_SCANCODE_LEFT) || K(SDL_SCANCODE_RIGHT)) return true;

        if (BitHelper.HasAny((uint)SDL_GetMouseState(null, null), SDL_BUTTON_LMASK)) return true;

        return pads.Exists(p =>
        {
            bool Held(SDL_GamepadButton b) => SDL_GetGamepadButton((SDL_Gamepad*)p, b);
            return Held(SDL_GAMEPAD_BUTTON_LEFT_STICK) || Held(SDL_GAMEPAD_BUTTON_RIGHT_STICK) ||
                Held(SDL_GAMEPAD_BUTTON_EAST) || Held(SDL_GAMEPAD_BUTTON_SOUTH) ||
                Held(SDL_GAMEPAD_BUTTON_START) || Held(SDL_GAMEPAD_BUTTON_BACK) ||
                Held(SDL_GAMEPAD_BUTTON_DPAD_LEFT) || Held(SDL_GAMEPAD_BUTTON_DPAD_RIGHT) ||
                Held(SDL_GAMEPAD_BUTTON_DPAD_UP) || Held(SDL_GAMEPAD_BUTTON_DPAD_DOWN);
        });
    }
}
