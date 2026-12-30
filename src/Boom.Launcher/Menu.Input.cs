using SDL;
using static SDL.SDL3;

namespace Boom.Launcher;

internal static unsafe partial class Program
{
    private sealed partial class Menu
    {
        private SDL_GamepadButton _Press(SDL_Event e, bool released)
        {
            if (view.InGame && view.Editor == null &&
                (SDL_EventType)e.type is SDL_EventType.SDL_EVENT_GAMEPAD_BUTTON_DOWN or SDL_EventType.SDL_EVENT_GAMEPAD_BUTTON_UP &&
                (SDL_GamepadButton)e.gbutton.button is SDL_GamepadButton.SDL_GAMEPAD_BUTTON_LEFT_STICK or SDL_GamepadButton.SDL_GAMEPAD_BUTTON_RIGHT_STICK)
                return released
                    ? (SDL_GamepadButton)e.gbutton.button : SDL_GamepadButton.SDL_GAMEPAD_BUTTON_INVALID;

            return view.Editor?.Press(_controls, e) ?? _controls.Press(e);
        }

        private (SDL_Scancode, SDL_GamepadButton) _ReadInput(SDL_Event e, bool released)
        {
            var type = (SDL_EventType)e.type;
            if (type is SDL_EventType.SDL_EVENT_DISPLAY_ADDED or SDL_EventType.SDL_EVENT_DISPLAY_REMOVED or
                SDL_EventType.SDL_EVENT_DISPLAY_CURRENT_MODE_CHANGED) view.RefreshDisplays();
            view.ObserveDevice(e);
            const SDL_Scancode none = SDL_Scancode.SDL_SCANCODE_UNKNOWN;
            var key = none;
            var button = _Press(e, released);
            if (type == SDL_EventType.SDL_EVENT_KEY_DOWN && !e.key.repeat)
            {
                _controller = false;
                if (!SettingsShortcut.IsSystemChord(e.key)) key = e.key.scancode;
            }

            if (button != SDL_GamepadButton.SDL_GAMEPAD_BUTTON_INVALID)
            {
                _controller = true;
                var device = type == SDL_EventType.SDL_EVENT_GAMEPAD_AXIS_MOTION ? e.gaxis.which : e.gbutton.which;
                view.Prompts.Connect(device, SDL_GetGamepadTypeForID(device));
                view.Prompts.Activate(device);
            }

            return (key, button);
        }
    }
}
