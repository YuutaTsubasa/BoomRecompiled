using SDL;
using static SDL.SDL_Scancode;
using static SDL.SDL_GamepadAxis;

namespace Boom.Launcher;

internal sealed class PhotoFlight
{
    private const int IDLE = 0, STEP = 1, DEAD_ZONE = 9200, FULL = 24800, TURN = 5, FINE = 2;
    private const int DRAG_LIMIT = 60, LENS_LIMIT = 6;
    private const float PIXELS_PER_DEGREE = 5;
    private readonly HashSet<SDL_Scancode> _held = [], _pressed = [];
    private readonly Dictionary<SDL_GamepadAxis, int> _axes = [];
    private SDL_JoystickID _device;
    private float _yaw, _pitch;
    private int _lens;

    internal void Clear()
    {
        _held.Clear();
        _pressed.Clear();
        _axes.Clear();
        _yaw = _pitch = _lens = IDLE;
    }

    internal bool Key(SDL_Scancode key, bool down)
    {
        if (key is not (SDL_SCANCODE_W or SDL_SCANCODE_A or SDL_SCANCODE_S or SDL_SCANCODE_D or
            SDL_SCANCODE_SPACE or SDL_SCANCODE_LCTRL or SDL_SCANCODE_RCTRL)) return false;

        if (!down) _held.Remove(key);
        else if (_held.Add(key)) _pressed.Add(key);
        return true;
    }

    internal bool Axis(SDL_JoystickID device, SDL_GamepadAxis axis, int value)
    {
        if (Math.Abs(value) < DEAD_ZONE)
        {
            if (_device == device) _axes.Remove(axis);
            return false;
        }

        if (_device != device) _axes.Clear();
        _device = device;
        _axes[axis] = value;
        return true;
    }

    internal void Look(float x, float y)
    {
        _yaw = Math.Clamp(_yaw + x / PIXELS_PER_DEGREE, -DRAG_LIMIT, DRAG_LIMIT);
        _pitch = Math.Clamp(_pitch - y / PIXELS_PER_DEGREE, -DRAG_LIMIT, DRAG_LIMIT);
    }

    internal void Wheel(float delta) => _lens = Math.Clamp(_lens - Math.Sign(delta), -LENS_LIMIT, LENS_LIMIT);

    private int _Key(SDL_Scancode key) => _held.Contains(key) || _pressed.Contains(key) ? STEP : IDLE;
    private int _Axis(SDL_GamepadAxis axis) => Math.Sign(_axes.GetValueOrDefault(axis));
    private int _Turn(SDL_GamepadAxis axis)
    {
        var value = _axes.GetValueOrDefault(axis);
        return Math.Sign(value) * (Math.Abs(value) >= FULL ? TURN : FINE);
    }

    internal CameraDelta Read()
    {
        var right = _Key(SDL_SCANCODE_D) - _Key(SDL_SCANCODE_A) + _Axis(SDL_GAMEPAD_AXIS_LEFTX);
        var forward = _Key(SDL_SCANCODE_W) - _Key(SDL_SCANCODE_S) - _Axis(SDL_GAMEPAD_AXIS_LEFTY);
        var up = _Key(SDL_SCANCODE_SPACE) - Math.Max(_Key(SDL_SCANCODE_LCTRL), _Key(SDL_SCANCODE_RCTRL)) +
            _Axis(SDL_GAMEPAD_AXIS_RIGHT_TRIGGER) - _Axis(SDL_GAMEPAD_AXIS_LEFT_TRIGGER);
        var change = new CameraDelta(right, forward, up, (int)_yaw + _Turn(SDL_GAMEPAD_AXIS_RIGHTX),
            (int)_pitch - _Turn(SDL_GAMEPAD_AXIS_RIGHTY), _lens);
        _pressed.Clear();
        _yaw -= (int)_yaw;
        _pitch -= (int)_pitch;
        _lens = IDLE;
        return change;
    }
}
