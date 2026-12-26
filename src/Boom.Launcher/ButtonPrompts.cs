using SDL;
using static SDL.SDL_GamepadButton;
using static SDL.SDL_GamepadType;

namespace Boom.Launcher;

internal enum PromptStyle { Auto, Nintendo, Xbox, PlayStation }

internal sealed class ButtonPrompts
{
    internal PromptStyle Choice { get; set; }
    private readonly Dictionary<SDL_JoystickID, SDL_GamepadType> _connected = new();
    private SDL_JoystickID _active;

    internal void Connect(SDL_JoystickID device, SDL_GamepadType type)
    {
        if (_connected.Count == 0) _active = device;
        _connected[device] = type;
    }

    internal void Disconnect(SDL_JoystickID device)
    {
        _connected.Remove(device);
        if (_active == device) _active = _connected.Keys.FirstOrDefault();
    }

    internal void Activate(SDL_JoystickID device)
    {
        if (_connected.ContainsKey(device)) _active = device;
    }

    internal PromptStyle Style => Choice != PromptStyle.Auto ? Choice : _connected.GetValueOrDefault(_active) switch
    {
        SDL_GAMEPAD_TYPE_PS3 or SDL_GAMEPAD_TYPE_PS4 or SDL_GAMEPAD_TYPE_PS5 => PromptStyle.PlayStation,
        SDL_GAMEPAD_TYPE_XBOX360 or SDL_GAMEPAD_TYPE_XBOXONE => PromptStyle.Xbox,
        _ => PromptStyle.Nintendo
    };

    internal string Label(SDL_GamepadButton button)
    {
        var style = Style;
        var ps = style == PromptStyle.PlayStation;
        var xbox = style == PromptStyle.Xbox;
        return button switch
        {
            SDL_GAMEPAD_BUTTON_EAST => ps ? "Circle" : xbox ? "B" : "A",
            SDL_GAMEPAD_BUTTON_SOUTH => ps ? "Cross" : xbox ? "A" : "B",
            SDL_GAMEPAD_BUTTON_WEST => ps ? "Square" : xbox ? "X" : "Y",
            SDL_GAMEPAD_BUTTON_NORTH => ps ? "Triangle" : xbox ? "Y" : "X",
            SDL_GAMEPAD_BUTTON_LEFT_SHOULDER => ps ? "L1" : xbox ? "LB" : "L",
            SDL_GAMEPAD_BUTTON_RIGHT_SHOULDER => ps ? "R1" : xbox ? "RB" : "R",
            ControlMap.LT => ps ? "L2" : xbox ? "LT" : "ZL",
            ControlMap.RT => ps ? "R2" : xbox ? "RT" : "ZR",
            SDL_GAMEPAD_BUTTON_LEFT_STICK when xbox => "LS",
            SDL_GAMEPAD_BUTTON_RIGHT_STICK when xbox => "RS",
            SDL_GAMEPAD_BUTTON_START => ps ? "Options" : xbox ? "Menu" : "+",
            SDL_GAMEPAD_BUTTON_BACK => ps ? "Share" : xbox ? "View" : "-",
            _ => ControlMap.PadName(button)
        };
    }
}
