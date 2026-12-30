using SDL;
using static SDL.SDL3;
using static SDL.SDL_EventType;
using static SDL.SDL_Scancode;
using static SDL.SDL_GamepadButton;

namespace Boom.Launcher;

internal static unsafe partial class Program
{
    private sealed partial class Menu
    {
        private void _PhotoEvent(SDL_Event e, bool released)
        {
            if (view.FlightEvent(e, ref _controller)) return;

            var (key, button) = _ReadInput(e, released);
            if (key == SDL_SCANCODE_F11)
            {
                ToggleMode();
                return;
            }

            if ((SDL_EventType)e.type is SDL_EVENT_MOUSE_BUTTON_DOWN or SDL_EVENT_MOUSE_MOTION or SDL_EVENT_MOUSE_WHEEL)
            {
                SDL_ConvertEventToRenderCoordinates(renderer, &e);
                if ((SDL_EventType)e.type != SDL_EVENT_MOUSE_MOTION) _controller = false;
                view.PhotoPointer(e);
                return;
            }

            if ((SDL_EventType)e.type == SDL_EVENT_KEY_DOWN && e.key.repeat &&
                e.key.scancode is SDL_SCANCODE_LEFT or SDL_SCANCODE_RIGHT or SDL_SCANCODE_UP or SDL_SCANCODE_DOWN)
                key = e.key.scancode;

            view.PhotoKey(_PhotoKey(key, button));
        }

        private SDL_Scancode _PhotoKey(SDL_Scancode key, SDL_GamepadButton button)
        {
            if (key is SDL_SCANCODE_F8 or SDL_SCANCODE_F12) return key;

            var action = button != SDL_GAMEPAD_BUTTON_INVALID
                ? view.MenuControls.Controller(button) : view.MenuControls.Keyboard(key);
            var mapped = ControlMap.Navigation(action);
            if (mapped is SDL_SCANCODE_RETURN or SDL_SCANCODE_ESCAPE) return mapped;

            return button switch
            {
                SDL_GAMEPAD_BUTTON_NORTH => SDL_SCANCODE_R,
                SDL_GAMEPAD_BUTTON_WEST => SDL_SCANCODE_TAB,
                _ when key is SDL_SCANCODE_R or SDL_SCANCODE_TAB => key,
                _ => mapped
            };
        }
    }
}

internal sealed unsafe partial class Picker
{
    internal bool FlightEvent(SDL_Event e, ref bool controller)
    {
        if (!_freeCamera) return false;

        var type = (SDL_EventType)e.type;
        if (type is SDL_EVENT_GAMEPAD_REMOVED or SDL_EVENT_WINDOW_FOCUS_LOST) _flight.Clear();
        if (type == SDL_EVENT_GAMEPAD_AXIS_MOTION)
        {
            if (_flight.Axis(e.gaxis.which, (SDL_GamepadAxis)e.gaxis.axis, e.gaxis.value))
            {
                controller = _cameraPage = true;
                Prompts.Activate(e.gaxis.which);
            }

            return true;
        }

        if (type is not (SDL_EVENT_KEY_DOWN or SDL_EVENT_KEY_UP)) return false;

        var key = e.key.scancode;
        if (!_cameraPage && key is SDL_SCANCODE_SPACE or SDL_SCANCODE_LCTRL or SDL_SCANCODE_RCTRL) return false;

        if (type == SDL_EVENT_KEY_UP) return _flight.Key(key, false);

        if (e.key.repeat || SettingsShortcut.IsSystemChord(e.key) || !_flight.Key(key, true)) return false;

        controller = false;
        _cameraPage = true;
        return true;
    }

    private void _SwapPhotoPage()
    {
        _flight.Clear();
        _cameraPage = !_cameraPage;
    }

    internal void PhotoKey(SDL_Scancode key)
    {
        if (_studio is not { } studio) return;

        if (_freeCamera && key is SDL_SCANCODE_Q or SDL_SCANCODE_E) _SwapPhotoPage();
        else if (key is SDL_SCANCODE_ESCAPE or SDL_SCANCODE_F8) _ClosePhoto();
        else if (_moving != CameraMove.None) return;
        else if (key is SDL_SCANCODE_RETURN or SDL_SCANCODE_F12) _SavePhoto(studio);
        else if (key == SDL_SCANCODE_TAB) studio.Hidden = !studio.Hidden;
        else if (key == SDL_SCANCODE_R) _ResetPhoto(studio);
        else if (_cameraPage) _CameraKey(key);
        else _AdjustPhoto(studio, key);
    }

    private static void _AdjustPhoto(PhotoStudio studio, SDL_Scancode key)
    {
        if (key is SDL_SCANCODE_LEFT or SDL_SCANCODE_RIGHT) studio.Select(key == SDL_SCANCODE_LEFT ? -STEP : STEP);
        else if (key is SDL_SCANCODE_UP or SDL_SCANCODE_DOWN) studio.Adjust(key == SDL_SCANCODE_UP ? STEP : -STEP);
    }

    internal void PhotoPointer(SDL_Event e)
    {
        if (_studio is not { } studio) return;

        var type = (SDL_EventType)e.type;
        if (type == SDL_EVENT_MOUSE_WHEEL && _cameraPage)
        {
            _flight.Wheel(e.wheel.y);
            return;
        }

        if (type == SDL_EVENT_MOUSE_MOTION && _freeCamera && (_cameraPage || studio.Edits.Zoom <= PhotoEdits.MIN_ZOOM) &&
            BitHelper.Mask((uint)e.motion.state, SDL_BUTTON_LMASK) != ORIGIN)
        {
            _cameraPage = true;
            _flight.Look(e.motion.xrel, e.motion.yrel);
            return;
        }

        if (_moving != CameraMove.None) return;

        if (type == SDL_EVENT_MOUSE_WHEEL)
        {
            _cameraPage = false;
            studio.Tool = PhotoTool.Zoom;
            studio.Adjust(Math.Sign(e.wheel.y));
            return;
        }

        if (type == SDL_EVENT_MOUSE_MOTION)
        {
            if (BitHelper.Mask((uint)e.motion.state, SDL_BUTTON_LMASK) != ORIGIN)
                studio.Drag(e.motion.xrel / WIDTH, e.motion.yrel / HEIGHT);
            return;
        }

        if (e.button.button == SDL_BUTTON_RIGHT) studio.Hidden = !studio.Hidden;
        else if (e.button.button == SDL_BUTTON_LEFT) _PhotoClick(studio, e.button.x - _layout.Left, e.button.y - _layout.Top);
    }

    private void _PhotoClick(PhotoStudio studio, float x, float y)
    {
        if (studio.Hidden)
        {
            studio.Hidden = false;
            return;
        }

        if (_CameraButtonHit(x, y))
        {
            _SwapPhotoPage();
            return;
        }

        if (x is < PHOTO_LEFT or >= PHOTO_RIGHT) return;

        if (y is >= PHOTO_TOP and < PHOTO_BOTTOM)
        {
            if (_cameraPage)
            {
                _CameraClick(x);
                return;
            }

            studio.Tool = PhotoStudio.TOOLS[(int)(x - PHOTO_LEFT) / PHOTO_STEP];
            studio.Adjust((x - PHOTO_LEFT) % PHOTO_STEP < PHOTO_MID ? -STEP : STEP);
            return;
        }

        const int half = 30, inset = 48;
        if (Math.Abs(y - PHOTO_FOOT) > half) return;

        if (x >= PHOTO_BACK_X - inset) _ClosePhoto();
        else if (x >= PHOTO_SAVE_X - inset) _SavePhoto(studio);
        else if (x >= PHOTO_HIDE_X - inset) studio.Hidden = true;
        else if (x >= PHOTO_RESET_X - inset) _ResetPhoto(studio);
    }
}
