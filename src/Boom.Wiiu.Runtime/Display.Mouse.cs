using SDL;
using static SDL.SDL3;
using static Boom.Wiiu.VpadButtons;
using static SDL.SDL_EventType;

namespace Boom.Wiiu;

internal static unsafe partial class Display
{
    private sealed partial class LocalPlayers
    {
        private readonly SDL_Window* _window;
        private bool _relative, _waitForRelease;

        private bool _Focused => SDL_GetKeyboardFocus() == _window && !TouchWindow.HasMouse &&
            (!MenuStartup.Embedded || MenuStartup.LauncherForeground);

        internal void MouseEvent(SDL_Event e)
        {
            var type = (SDL_EventType)e.type;
            if (type == SDL_EVENT_KEY_DOWN && !e.key.repeat && e.key.scancode == SDL_Scancode.SDL_SCANCODE_F7)
            {
                if (_relative) _ReleaseMouse();
                else if (e.key.windowID == SDL_GetWindowID(_window)) _CaptureMouse();
                return;
            }

            if (!_relative) return;

            switch (type)
            {
                case SDL_EVENT_WINDOW_FOCUS_LOST or SDL_EVENT_WINDOW_MINIMIZED or SDL_EVENT_WINDOW_HIDDEN
                    when e.window.windowID == SDL_GetWindowID(_window):
                    _ReleaseMouse();
                    break;
                case SDL_EVENT_MOUSE_MOTION when e.motion.which != SDL_TOUCH_MOUSEID &&
                    e.motion.windowID == SDL_GetWindowID(_window):
                    Misc.MOUSE.Motion(e.motion.xrel, e.motion.yrel);
                    break;
                case SDL_EVENT_MOUSE_BUTTON_DOWN or SDL_EVENT_MOUSE_BUTTON_UP when e.button.which != SDL_TOUCH_MOUSEID &&
                    e.button.windowID == SDL_GetWindowID(_window):
                    var action = Profiles[_slots.KeyboardPlayer].Mouse.Action(e.button.button);
                    Misc.MOUSE.Button(e.button.button, _ButtonMask(action), type == SDL_EVENT_MOUSE_BUTTON_DOWN);
                    break;
            }
        }

        private void _CaptureMouse()
        {
            var owner = _slots.KeyboardOwner;
            if (owner < NO_INPUT || !Profiles[owner].Mouse.Enabled || _expand || TouchWindow.Swapped || !_Focused) return;

            if ((uint)SDL_GetMouseState(null, null) != NO_INPUT || !SDL_SetWindowRelativeMouseMode(_window, true)) return;

            Misc.Touch = NO_INPUT;
            Misc.MOUSE.Capture(owner, Profiles[owner].Mouse, System.Diagnostics.Stopwatch.GetTimestamp());
            _relative = true;
        }

        private void _ReleaseMouse()
        {
            if (!_relative) return;

            Misc.MOUSE.Release();
            SDL_SetWindowRelativeMouseMode(_window, false);
            _relative = false;
            _waitForRelease = true;
        }

        private void _UpdateMouse(bool captured)
        {
            if (!_relative) return;

            if (!captured && Misc.MOUSE.Active && !_expand && !TouchWindow.Swapped && _Focused) return;

            _ReleaseMouse();
        }

        internal bool BlockTouch()
        {
            if (_relative) return true;

            if (!_waitForRelease) return false;

            _waitForRelease = BitHelper.HasAny((uint)SDL_GetMouseState(null, null), LEFT_MOUSE);
            return true;
        }

        private static uint _ButtonMask(ControlId action) => action switch
        {
            ControlId.A => A, ControlId.B => B, ControlId.X => X, ControlId.Y => Y,
            ControlId.L => L, ControlId.R => R, ControlId.ZL => ZL, ControlId.ZR => ZR,
            ControlId.LeftStick => STICK_L, ControlId.RightStick => STICK_R,
            ControlId.Start => PLUS, ControlId.Select => MINUS,
            ControlId.Up => UP, ControlId.Down => DOWN, ControlId.Left => LEFT, ControlId.Right => RIGHT,
            _ => NO_INPUT
        };
    }
}
