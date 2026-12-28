using SDL;
using static SDL.SDL_EventType;
using static SDL.SDL_GamepadButton;

namespace Boom;

// SDL can treat the embedded game as background while the launcher owns the foreground window.
internal sealed class EmbeddedGamepadInput : IDisposable
{
    private const string ENABLED = "1";
    private bool _enabled;

    internal void Update(bool launcherForeground)
    {
        if (_enabled == launcherForeground) return;

        if (launcherForeground)
        {
            _enabled = SDL3.SDL_SetHint(SDL3.SDL_HINT_JOYSTICK_ALLOW_BACKGROUND_EVENTS, ENABLED);
            return;
        }

        SDL3.SDL_ResetHint(SDL3.SDL_HINT_JOYSTICK_ALLOW_BACKGROUND_EVENTS);
        _enabled = false;
    }

    public void Dispose() => Update(false);
}

internal sealed class SettingsShortcut
{
    private readonly Dictionary<SDL_JoystickID, StickPress> _sticks = new();
    internal void Reset() => _sticks.Clear();
    internal bool Pressed(SDL_JoystickID id, bool left, ulong now) =>
        _sticks.TryGetValue(id, out var state) && state.Pressed(left, now);

    internal static bool IsSystemChord(SDL_KeyboardEvent key) =>
        key.scancode is >= SDL_Scancode.SDL_SCANCODE_F1 and <= SDL_Scancode.SDL_SCANCODE_F4 &&
        (key.mod.HasFlag(SDL_Keymod.SDL_KMOD_LALT) || key.mod.HasFlag(SDL_Keymod.SDL_KMOD_RALT) ||
         key.mod.HasFlag(SDL_Keymod.SDL_KMOD_LGUI) || key.mod.HasFlag(SDL_Keymod.SDL_KMOD_RGUI));

    internal bool Handle(SDL_Event e, bool inMenu, out bool released)
    {
        released = false;
        var type = (SDL_EventType)e.type;
        if (type == SDL_EVENT_KEY_DOWN)
            return !e.key.repeat && e.key.scancode == SDL_Scancode.SDL_SCANCODE_F1 && !IsSystemChord(e.key);

        if (type == SDL_EVENT_GAMEPAD_REMOVED) _sticks.Remove(e.gdevice.which);
        if (type is not (SDL_EVENT_GAMEPAD_BUTTON_DOWN or SDL_EVENT_GAMEPAD_BUTTON_UP)) return false;

        var button = (SDL_GamepadButton)e.gbutton.button;
        if (button is not (SDL_GAMEPAD_BUTTON_LEFT_STICK or SDL_GAMEPAD_BUTTON_RIGHT_STICK)) return false;

        var id = e.gbutton.which;
        if (!_sticks.TryGetValue(id, out var state)) _sticks[id] = state = new();
        return state.Change(button == SDL_GAMEPAD_BUTTON_LEFT_STICK, type == SDL_EVENT_GAMEPAD_BUTTON_DOWN,
            e.gbutton.timestamp / NANOS_PER_MS, inMenu, out released);
    }

    private const ulong NANOS_PER_MS = 1000000;
}

internal sealed class StickPress
{
    private const ulong NO_TAP = 0, GRACE_MS = 100, TAP_MS = 40;
    private bool _left, _right, _consumed;
    private ulong _leftAt, _rightAt, _leftTap, _rightTap;

    internal bool Change(bool left, bool down, ulong now, bool inMenu, out bool released)
    {
        released = false;
        ref var held = ref (left ? ref _left : ref _right);
        ref var start = ref (left ? ref _leftAt : ref _rightAt);
        ref var tap = ref (left ? ref _leftTap : ref _rightTap);
        if (held == down) return false;

        held = down;
        if (down) start = now;
        if (_left && _right && !_consumed)
        {
            _Consume();
            return true;
        }

        if (inMenu && !down) _Consume();
        if (!inMenu && !down && !_consumed)
        {
            released = true;
            if (now - start < GRACE_MS) tap = now + TAP_MS;
        }

        if (!_left && !_right) _consumed = false;
        return false;
    }

    private void _Consume()
    {
        _consumed = _left || _right;
        _leftTap = _rightTap = NO_TAP;
    }

    internal bool Pressed(bool left, ulong now) => !_consumed && (left
        ? _left && now - _leftAt >= GRACE_MS || now < _leftTap
        : _right && now - _rightAt >= GRACE_MS || now < _rightTap);
}
