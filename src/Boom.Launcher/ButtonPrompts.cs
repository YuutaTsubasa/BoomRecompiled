using SDL;
using static SDL.SDL_GamepadButton;
using static SDL.SDL_GamepadType;

namespace Boom.Launcher;

internal enum PromptStyle { Auto, Nintendo, Xbox, PlayStation }

internal sealed class ButtonPrompts
{
    internal const string SETTING = "prompts";
    internal PromptStyle Choice { get; set; }
    private readonly Dictionary<SDL_JoystickID, SDL_GamepadType> _connected = new();
    private SDL_JoystickID _active;
    internal SDL_JoystickID Active => _active;

    internal unsafe void ObserveDevice(SDL_Event e)
    {
        var type = (SDL_EventType)e.type;
        if (type == SDL_EventType.SDL_EVENT_GAMEPAD_ADDED) SDL3.SDL_OpenGamepad(e.gdevice.which);
        if (type is SDL_EventType.SDL_EVENT_GAMEPAD_ADDED or SDL_EventType.SDL_EVENT_GAMEPAD_REMAPPED)
            Connect(e.gdevice.which, SDL3.SDL_GetGamepadTypeForID(e.gdevice.which));
        if (type == SDL_EventType.SDL_EVENT_GAMEPAD_REMOVED) Disconnect(e.gdevice.which);
        if (type != SDL_EventType.SDL_EVENT_GAMEPAD_BUTTON_DOWN) return;

        Activate(e.gbutton.which);
    }

    internal void Connect(SDL_JoystickID device, SDL_GamepadType type)
    {
        if (_connected.Count == 0) _active = device;
        _connected[device] = type;
    }

    internal void Disconnect(SDL_JoystickID device)
    {
        _connected.Remove(device);
        if (_active != device) return;

        _active = _connected.Keys.FirstOrDefault();
    }

    internal void Activate(SDL_JoystickID device)
    {
        if (!_connected.ContainsKey(device)) return;

        _active = device;
    }

    internal bool PlayStation() => _connected.GetValueOrDefault(_active) == SDL_GAMEPAD_TYPE_UNKNOWN
        ? Choice == PromptStyle.PlayStation : _deviceStyle == PromptStyle.PlayStation;

    internal PromptStyle Style => Choice != PromptStyle.Auto ? Choice : _deviceStyle;
    internal PromptStyle Resolve(PromptStyle choice, SDL_GamepadType device) =>
        choice != PromptStyle.Auto
            ? choice
            : device == SDL_GAMEPAD_TYPE_UNKNOWN
                ? _deviceStyle
                : _Style(device);
    private PromptStyle _deviceStyle => _Style(_connected.GetValueOrDefault(_active));
    private static PromptStyle _Style(SDL_GamepadType device) => device switch
    {
        SDL_GAMEPAD_TYPE_PS3 or SDL_GAMEPAD_TYPE_PS4 or SDL_GAMEPAD_TYPE_PS5 => PromptStyle.PlayStation,
        SDL_GAMEPAD_TYPE_XBOX360 or SDL_GAMEPAD_TYPE_XBOXONE => PromptStyle.Xbox,
        _ => PromptStyle.Nintendo
    };

    internal const string CIRCLE = "Circle", CROSS = "Cross", SQUARE = "Square", TRIANGLE = "Triangle";
    private static readonly Dictionary<SDL_GamepadButton, (string Nintendo, string Xbox, string PlayStation)> LABELS = new()
    {
        [SDL_GAMEPAD_BUTTON_EAST] = ("A", "B", CIRCLE),
        [SDL_GAMEPAD_BUTTON_SOUTH] = ("B", "A", CROSS),
        [SDL_GAMEPAD_BUTTON_WEST] = ("Y", "X", SQUARE),
        [SDL_GAMEPAD_BUTTON_NORTH] = ("X", "Y", TRIANGLE),
        [SDL_GAMEPAD_BUTTON_LEFT_SHOULDER] = ("L", "LB", "L1"),
        [SDL_GAMEPAD_BUTTON_RIGHT_SHOULDER] = ("R", "RB", "R1"),
        [ControlMap.LT] = ("ZL", "LT", "L2"),
        [ControlMap.RT] = ("ZR", "RT", "R2"),
        [SDL_GAMEPAD_BUTTON_LEFT_STICK] = ("L3", "LS", "L3"),
        [SDL_GAMEPAD_BUTTON_RIGHT_STICK] = ("R3", "RS", "R3"),
        [SDL_GAMEPAD_BUTTON_START] = ("+", "Menu", "Options"),
        [SDL_GAMEPAD_BUTTON_BACK] = ("-", "View", "Share")
    };

    internal string Label(SDL_GamepadButton button) => Label(button, Style);

    internal static string Label(SDL_GamepadButton button, PromptStyle style)
    {
        if (!LABELS.TryGetValue(button, out var names)) return ControlMap.PadName(button);

        return style switch
        {
            PromptStyle.PlayStation => names.PlayStation,
            PromptStyle.Xbox => names.Xbox,
            _ => names.Nintendo
        };
    }
}
