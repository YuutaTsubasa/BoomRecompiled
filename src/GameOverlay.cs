using SDL;
using static SDL.SDL3;
using static SDL.SDL_Scancode;
using static SDL.SDL_GamepadButton;
using static SDL.SDL_EventType;

namespace Boom;

internal static unsafe class GameOverlay
{
    private static readonly Dictionary<SDL_JoystickID, StickPress> STICKS = new();
    private static readonly GameMenu MENU = new();
    internal static readonly PauseNavigation NAVIGATION = new();
    private static bool _draining, _changed;
    private static ulong _redrawAt;
    private const int EXIT_NORMAL = 0;
    private const ulong IMMEDIATE = 0;
    private const ulong REDRAW_MS = 32;
    private const float AXIS = .5f;
    internal static float DeadZone => MENU.DeadZone;
    internal static bool Open => MENU.Open;
    internal static bool NativePause { get; set; }

    internal static bool RoutePause(int row, bool handheld, bool up, bool down, float axis, bool accept, bool back, bool click)
    {
        int count;
        var enter = SDL_GetKeyboardState(&count)[(int)SDL_SCANCODE_RETURN];
        var action = NAVIGATION.Route(row, handheld, up || axis > AXIS, down || axis < -AXIS,
            accept || enter, back && !enter, click);
        if (action == PauseAction.Settings) _EnterSettings();
        return action != PauseAction.Forward;
    }

    private static void _EnterSettings()
    {
        if (Open) return;

        MENU.Key(MenuKey.Toggle);
        _Transition();
    }

    private static void _Transition()
    {
        STICKS.Values.ToList().ForEach(s => s.Consume());
        _draining = !Open;
        _changed = Open;
        _redrawAt = IMMEDIATE;
        MenuPanel.Hide();
        MenuStartup.PauseGame(Open);
    }

    internal static bool Stick(SDL_Gamepad* pad, bool left) =>
        STICKS.TryGetValue(SDL_GetGamepadID(pad), out var state) && state.Pressed(left, SDL_GetTicks());

    private static MenuKey _Key(SDL_Scancode key) => key switch
    {
        SDL_SCANCODE_F1 => MenuKey.Toggle,
        SDL_SCANCODE_UP => MenuKey.Up,
        SDL_SCANCODE_DOWN => MenuKey.Down,
        SDL_SCANCODE_LEFT => MenuKey.Left,
        SDL_SCANCODE_RIGHT => MenuKey.Right,
        SDL_SCANCODE_RETURN => MenuKey.Accept,
        SDL_SCANCODE_ESCAPE => MenuKey.Back,
        _ => MenuKey.None
    };

    private static MenuKey _SettingsKey(SDL_Scancode key, bool handheld)
    {
        if (key == SDL_SCANCODE_X) return handheld ? MenuKey.Accept : MenuKey.Back;

        if (key == SDL_SCANCODE_Z) return handheld ? MenuKey.Back : MenuKey.Accept;

        return _Key(key);
    }

    private static MenuKey _Button(SDL_GamepadButton button) => button switch
    {
        SDL_GAMEPAD_BUTTON_DPAD_UP => MenuKey.Up,
        SDL_GAMEPAD_BUTTON_DPAD_DOWN => MenuKey.Down,
        SDL_GAMEPAD_BUTTON_DPAD_LEFT => MenuKey.Left,
        SDL_GAMEPAD_BUTTON_DPAD_RIGHT => MenuKey.Right,
        SDL_GAMEPAD_BUTTON_EAST or SDL_GAMEPAD_BUTTON_START => MenuKey.Accept,
        SDL_GAMEPAD_BUTTON_SOUTH or SDL_GAMEPAD_BUTTON_BACK => MenuKey.Back,
        _ => MenuKey.None
    };

    private static MenuKey _Pad(SDL_GamepadButtonEvent button, bool down, out bool expand)
    {
        expand = false;
        var code = (SDL_GamepadButton)button.button;
        if (code is not (SDL_GAMEPAD_BUTTON_LEFT_STICK or SDL_GAMEPAD_BUTTON_RIGHT_STICK))
            return down ? _Button(code) : MenuKey.None;

        if (!STICKS.TryGetValue(button.which, out var state)) STICKS[button.which] = state = new();
        return state.Change(code == SDL_GAMEPAD_BUTTON_LEFT_STICK, down, SDL_GetTicks(), Open, out expand)
            ? MenuKey.Toggle : MenuKey.None;
    }

    private static void _Input(SDL_Event e, SDL_EventType type, SDL_Window* window, bool handheld)
    {
        if (type == SDL_EVENT_KEY_DOWN && !e.key.repeat) MENU.Key(_SettingsKey(e.key.scancode, handheld));
        if (type is SDL_EVENT_GAMEPAD_BUTTON_DOWN or SDL_EVENT_GAMEPAD_BUTTON_UP)
        {
            MENU.Key(_Pad(e.gbutton, type == SDL_EVENT_GAMEPAD_BUTTON_DOWN, out var expand));
            if (handheld && expand) MENU.Expanded = !MENU.Expanded;
        }

        if (!Open || type != SDL_EVENT_MOUSE_BUTTON_DOWN || e.button.button != SDL_BUTTON_LEFT ||
            e.button.windowID != SDL_GetWindowID(window)) return;

        int width, height;
        SDL_GetWindowSize(window, &width, &height);
        var (x, y, scale) = ScreenLayout.Fit(width, height);
        if (scale <= 0) return;

        MENU.Click((e.button.x - x) / scale - GameMenu.X, (e.button.y - y) / scale - GameMenu.Y);
    }

    internal static bool Handle(SDL_Event e, SDL_Window* window, ref ScreenMode mode, ref bool expanded,
        Action<float> volume, Action<int> exit, bool handheld)
    {
        var type = (SDL_EventType)e.type;
        if (type == SDL_EVENT_GAMEPAD_REMOVED) STICKS.Remove(e.gdevice.which);
        if (type is not (SDL_EVENT_KEY_DOWN or SDL_EVENT_GAMEPAD_BUTTON_DOWN or SDL_EVENT_GAMEPAD_BUTTON_UP
            or SDL_EVENT_MOUSE_BUTTON_DOWN)) return false;

        MENU.Mode = mode;
        MENU.Expanded = expanded;
        var wasOpen = Open;
        var oldVolume = MENU.Volume;
        _Input(e, type, window, handheld);
        mode = MENU.Mode;
        expanded = MENU.Expanded;
        if (!wasOpen && !Open) return false;

        if (oldVolume != MENU.Volume) volume((float)MENU.Volume / GameMenu.PERCENT);
        if (wasOpen != Open) _Transition();
        _changed = Open;
        _redrawAt = IMMEDIATE;
        if (MENU.Exit) exit(EXIT_NORMAL);
        return true;
    }

    internal static bool Capture(List<nint> pads, Action redraw, ScreenMode mode, bool expanded, bool handheld)
    {
        if (Open)
        {
            if (_changed || MENU.Mode != mode || MENU.Expanded != expanded)
            {
                MENU.Mode = mode;
                MENU.Expanded = expanded;
                MenuPanel.Update(MENU, handheld);
                _changed = false;
            }

            var now = SDL_GetTicks();
            if (now >= _redrawAt)
            {
                _redrawAt = now + REDRAW_MS;
                redraw();
            }

            return true;
        }

        if (!_draining) return false;

        _draining = _Held(pads);
        return true;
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
            return Held(SDL_GAMEPAD_BUTTON_EAST) || Held(SDL_GAMEPAD_BUTTON_SOUTH) ||
                Held(SDL_GAMEPAD_BUTTON_START) || Held(SDL_GAMEPAD_BUTTON_BACK) ||
                Held(SDL_GAMEPAD_BUTTON_DPAD_LEFT) || Held(SDL_GAMEPAD_BUTTON_DPAD_RIGHT) ||
                Held(SDL_GAMEPAD_BUTTON_DPAD_UP) || Held(SDL_GAMEPAD_BUTTON_DPAD_DOWN);
        });
    }
}
