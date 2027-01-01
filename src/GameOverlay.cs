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
    private const ulong NO_TIMESTAMP = 0;
    private static readonly BackgroundPlayback PLAYBACK = new(MenuStartup.PauseGame);
    internal static bool DialogueEnabled => PLAYBACK.Options.Music.Mode is MusicMode.Dialogue or MusicMode.Both;
    internal static bool MusicEnabled => PLAYBACK.Options.Music.Mode != MusicMode.Off;
    internal static float MusicGain(bool dialogue) => PLAYBACK.MusicGain(dialogue);
    internal static bool Muted => _open || PLAYBACK.Muted;
    private static int _cameraMove;
    internal static bool InSettings => _open;
    internal static void QueueMove(CameraMove move) => Interlocked.Exchange(ref _cameraMove, (int)move);
    internal static CameraMove TakeMove() => (CameraMove)Interlocked.Exchange(ref _cameraMove, (int)CameraMove.None);
    private static int _photoPending;
    internal static bool TakePhotoRequest() => Interlocked.Exchange(ref _photoPending, IDLE_PHOTO) != IDLE_PHOTO;
    private const int IDLE_PHOTO = 0, PENDING_PHOTO = 1;
    internal static void QueuePhoto() => Interlocked.Exchange(ref _photoPending, PENDING_PHOTO);
    private static bool _draining, _requested, _photo;
    internal static bool Photos { get; private set; }
    private static bool Available => MenuStartup.Settings != null;
    private static bool _open, _confirmSingle;

    internal static void AskSingle()
    {
        if (!Available || _open || _draining) return;

        _requested = _confirmSingle = true;
    }

    private static readonly ControlEvents EVENTS = new();
    private static readonly SDL_GamepadButton[] PHYSICAL = Enum.GetValues<SDL_GamepadButton>()
        .Where(pad => pad > SDL_GAMEPAD_BUTTON_INVALID && pad < SDL_GAMEPAD_BUTTON_COUNT).ToArray();
    private static ControlMap _controls = null!;

    internal static ControlMap Controls => _controls;
    internal static int Revision { get; private set; }

    internal static void Configure(bool tv)
    {
        Photos = tv && Environment.GetEnvironmentVariable(MenuPreview.PHOTO_SETTING) == MenuPreview.VERSION;
        _controls = ControlMap.Gameplay(tv);
        Reload();
    }

    internal static void Reload()
    {
        Revision++;
        EVENTS.Reset();
        var path = Environment.GetEnvironmentVariable(ControlMap.SETTING);
        _controls.Load(path);
        PLAYBACK.Options = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS() ? default : BackgroundOptions.Load(path);
    }

    internal static bool Key(SDLBool* keys, int count, ControlId id, ControlMap? map = null)
    {
        var code = (map ?? _controls).Key(id);
        return code != SDL_SCANCODE_UNKNOWN && (int)code < count && keys[(int)code];
    }

    internal static int StickValue(SDL_Gamepad* pad, SDL_GamepadButton button) => button switch
    {
        ControlMap.STICK_LEFT => -SDL_GetGamepadAxis(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTX),
        ControlMap.STICK_RIGHT => SDL_GetGamepadAxis(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTX),
        ControlMap.STICK_UP => -SDL_GetGamepadAxis(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTY),
        ControlMap.STICK_DOWN => SDL_GetGamepadAxis(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTY),
        _ => throw new ArgumentOutOfRangeException(nameof(button))
    };

    internal static bool Button(SDL_Gamepad* pad, ControlId id, ControlMap? map = null) => (map ?? _controls).Pad(id) switch
    {
        SDL_GAMEPAD_BUTTON_INVALID => false,
        SDL_GAMEPAD_BUTTON_LEFT_STICK => Stick(pad, true),
        SDL_GAMEPAD_BUTTON_RIGHT_STICK => Stick(pad, false),
        ControlMap.LT => SDL_GetGamepadAxis(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFT_TRIGGER) > ControlEvents.TRIGGER,
        ControlMap.RT => SDL_GetGamepadAxis(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHT_TRIGGER) > ControlEvents.TRIGGER,
        var button when ControlMap.IsStick(button) => StickValue(pad, button) > ControlEvents.TRIGGER,
        var button => SDL_GetGamepadButton(pad, button)
    };

    internal static SDL_Scancode Shortcut(SDL_Event e, bool released, ControlMap? map = null)
    {
        if ((SDL_EventType)e.type == SDL_EVENT_KEY_DOWN && SettingsShortcut.IsSystemChord(e.key))
            return SDL_SCANCODE_UNKNOWN;

        map ??= _controls;
        var button = EVENTS.Press(e, map.Handheld);
        if (Available && button is SDL_GAMEPAD_BUTTON_LEFT_STICK or SDL_GAMEPAD_BUTTON_RIGHT_STICK)
            return SDL_SCANCODE_UNKNOWN;

        if (Available && released) button = (SDL_GamepadButton)e.gbutton.button;

        var action = (SDL_EventType)e.type == SDL_EVENT_KEY_DOWN && !e.key.repeat
            ? map.Keyboard(e.key.scancode) : map.Controller(button);
        if ((SDL_EventType)e.type == SDL_EVENT_KEY_DOWN) _CaptureKey(e.key, action);
        return action switch
        {
            ControlId.Expand => SDL_SCANCODE_F2,
            ControlId.Cycle => SDL_SCANCODE_F3,
            ControlId.Swap => SDL_SCANCODE_F4,
            _ => SDL_SCANCODE_UNKNOWN
        };
    }

    private static void _CaptureKey(SDL_KeyboardEvent key, ControlId action)
    {
        GameScreenshot.Request(key, action);
        if (key.repeat || key.scancode != SDL_SCANCODE_F8) return;

        RequestPhoto(action);
    }

    internal static void RequestPhoto(ControlId action)
    {
        if (!Photos || !Available || LiveLink.Active || _open || _draining || _requested || action != ControlId.None) return;

        _requested = _photo = true;
    }

    internal static bool Stick(SDL_Gamepad* pad, bool left) =>
        Available ? SHORTCUT.Pressed(SDL_GetGamepadID(pad), left, SDL_GetTicks()) :
        SDL_GetGamepadButton(pad, left ? SDL_GAMEPAD_BUTTON_LEFT_STICK : SDL_GAMEPAD_BUTTON_RIGHT_STICK);

    internal static bool Handle(SDL_Event e, out bool released)
    {
        var type = (SDL_EventType)e.type;
        if (!Available)
        {
            released = false;
            return false;
        }

        if (LiveLink.Active)
        {
            if (SHORTCUT.Handle(e, false, out released)) MenuStartup.Settings!.Send(MenuPipe.Notice.LinkBack);
            return type is SDL_EVENT_KEY_DOWN or SDL_EVENT_GAMEPAD_BUTTON_DOWN or SDL_EVENT_GAMEPAD_BUTTON_UP;
        }

        if (!_open && type == SDL_EVENT_KEY_DOWN && !e.key.repeat && e.key.scancode == SDL_SCANCODE_F11)
        {
            released = false;
            if (!TouchWindow.Visible) MenuStartup.Settings!.Send(MenuPipe.Notice.ToggleWindow);
            return true;
        }

        if (SHORTCUT.Handle(e, _open || _draining, out released) && !_open && !_draining) _requested = true;
        return (_open || _requested || _draining) && type is SDL_EVENT_KEY_DOWN or SDL_EVENT_MOUSE_BUTTON_DOWN
            or SDL_EVENT_GAMEPAD_BUTTON_DOWN or SDL_EVENT_GAMEPAD_BUTTON_UP or SDL_EVENT_GAMEPAD_AXIS_MOTION;
    }

    internal static bool Capture(SDL_Window* window, List<nint> pads, ScreenMode current,
        Func<MenuPreview?> snapshot, Action<ScreenMode> apply, ControlMap[]? profiles = null, bool coop = false)
    {
        LiveLink.Layout(current, apply);
        if (LiveLink.Blocked)
        {
            _requested = false;
            _draining = true;
            _Background(window);
            return true;
        }

        return _Capture(window, pads, current, snapshot, apply, profiles, coop);
    }

    private static MenuPreview? _Preview(Func<MenuPreview?> snapshot)
    {
        var preview = Environment.GetEnvironmentVariable(MenuPreview.SETTING) == MenuPreview.VERSION ? snapshot() : null;
        if (preview?.Photo != null) preview.OpenPhoto = _photo && !_confirmSingle;
        _photo = false;
        return preview;
    }

    private static bool _Capture(SDL_Window* window, List<nint> pads, ScreenMode current,
        Func<MenuPreview?> snapshot, Action<ScreenMode> apply, ControlMap[]? profiles, bool coop)
    {
        if (_requested)
        {
            _requested = false;
            SHORTCUT.Reset();
            var preview = _Preview(snapshot);
            PLAYBACK.Update(primary: false, secondary: false, overlay: true, now: NO_TIMESTAMP);
            var request = new MenuPipe.Request(current, coop, coop && _confirmSingle);
            _confirmSingle = false;
            _open = SDL_HideWindow(window) && MenuStartup.Request(request, preview);
            if (!_open) _Restore(window);
        }

        if (_open)
        {
            if (!MenuStartup.Resumed(out var mode)) return true;

            TouchWindow.ReloadDisplays();
            Reload();
            if (mode != current) apply(mode);
            _Restore(window);
        }

        if (_Background(window))
        {
            _draining = true;
            return true;
        }

        if (!_draining) return false;

        _draining = _Held(pads, profiles);
        if (!_draining) SHORTCUT.Reset();
        return true;
    }

    private static bool _Background(SDL_Window* window)
    {
        if (PLAYBACK.Options == default)
            return PLAYBACK.Update(primary: true, secondary: false, overlay: false, now: NO_TIMESTAMP);

        var focus = SDL_GetKeyboardFocus();
        var primary = MenuStartup.Embedded ? MenuStartup.ParentForeground : focus == window;
        var secondary = TouchWindow.Visible && focus != null && focus == TouchWindow.Window;
        return PLAYBACK.Update(primary, secondary, overlay: false, SDL_GetTicks());
    }

    internal static void Stop() => PLAYBACK.Update(primary: true, secondary: false, overlay: false, now: NO_TIMESTAMP);

    private static void _Restore(SDL_Window* window)
    {
        _open = false;
        _draining = true;
        SHORTCUT.Reset();
        SDL_ShowWindow(window);
        SDL_RaiseWindow(window);
        MenuStartup.FitWindow();
    }

    private static bool _Held(List<nint> pads, ControlMap[]? profiles)
    {
        int count;
        var keys = SDL_GetKeyboardState(&count);
        var limit = count;
        bool Held(ControlMap map) => Array.Exists(map.Actions, id => Key(keys, limit, id, map));
        if (profiles == null ? Held(_controls) : Array.Exists(profiles, Held)) return true;

        if (BitHelper.HasAny((uint)SDL_GetMouseState(null, null), SDL_BUTTON_LMASK)) return true;

        return pads.Exists(p => Array.Exists(PHYSICAL, b => SDL_GetGamepadButton((SDL_Gamepad*)p, b)) ||
            SDL_GetGamepadAxis((SDL_Gamepad*)p, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFT_TRIGGER) > ControlEvents.TRIGGER ||
            SDL_GetGamepadAxis((SDL_Gamepad*)p, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHT_TRIGGER) > ControlEvents.TRIGGER);
    }
}
