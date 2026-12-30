using SDL;
using static SDL.SDL_Scancode;
using static SDL.SDL_GamepadAxis;

namespace Boom.Launcher;

internal sealed class PhotoFlight
{
    private const int IDLE = 0, STEP = 1, DEAD_ZONE = 9200, FULL = 30000, TURN = 3;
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
    private int _Axis(SDL_GamepadAxis axis, int limit = CameraDelta.MAX_TRAVEL)
    {
        var value = _axes.GetValueOrDefault(axis);
        if (value == IDLE) return IDLE;

        var travel = Math.Clamp(Math.Abs(value) - DEAD_ZONE, IDLE, FULL - DEAD_ZONE);
        return Math.Sign(value) * (STEP + travel * (limit - STEP) / (FULL - DEAD_ZONE));
    }

    private static int _Travel(int keyboard, int controller) =>
        keyboard == IDLE ? controller : keyboard * CameraDelta.MAX_TRAVEL;

    internal CameraDelta Read()
    {
        var right = _Travel(_Key(SDL_SCANCODE_D) - _Key(SDL_SCANCODE_A), _Axis(SDL_GAMEPAD_AXIS_LEFTX));
        var forward = _Travel(_Key(SDL_SCANCODE_W) - _Key(SDL_SCANCODE_S), -_Axis(SDL_GAMEPAD_AXIS_LEFTY));
        var up = _Travel(_Key(SDL_SCANCODE_SPACE) - Math.Max(_Key(SDL_SCANCODE_LCTRL), _Key(SDL_SCANCODE_RCTRL)),
            _Axis(SDL_GAMEPAD_AXIS_RIGHT_TRIGGER) - _Axis(SDL_GAMEPAD_AXIS_LEFT_TRIGGER));
        var change = new CameraDelta(right, forward, up, (int)_yaw + _Axis(SDL_GAMEPAD_AXIS_RIGHTX, TURN),
            (int)_pitch - _Axis(SDL_GAMEPAD_AXIS_RIGHTY, TURN), _lens);
        _pressed.Clear();
        _yaw -= (int)_yaw;
        _pitch -= (int)_pitch;
        _lens = IDLE;
        return change;
    }
}
