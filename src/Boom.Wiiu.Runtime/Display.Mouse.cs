using SDL;
using static SDL.SDL3;
using static Boom.Wiiu.VpadButtons;
using static SDL.SDL_EventType;
using Notice = Boom.Launcher.MenuPipe.Notice;

namespace Boom.Wiiu;

internal static unsafe partial class Display
{
    private sealed partial class LocalPlayers
    {
        private readonly SDL_Window* _window;
        private bool _relative, _waitForRelease;

        private SDL_WindowID _camera;
        private SDL_Window* _tv => TouchWindow.Swapped ? TouchWindow.Window : _window;
        private readonly EmbeddedPointer _pointer = EmbeddedPointer.Windows(MenuStartup.ChildCenter);
        private static bool _EmbeddedTv => MenuStartup.Embedded && !TouchWindow.Swapped;
        private bool _Focused => _tv != null && (_EmbeddedTv
            ? MenuStartup.ChildFocused && !TouchWindow.HasMouse
            : SDL_GetKeyboardFocus() == _tv && (TouchWindow.Swapped
                ? TouchWindow.Visible && TouchWindow.HasMouse : !TouchWindow.HasMouse));

        internal void MouseEvent(SDL_Event e)
        {
            var type = (SDL_EventType)e.type;
            if (type == SDL_EVENT_KEY_DOWN && !e.key.repeat && e.key.scancode == SDL_Scancode.SDL_SCANCODE_F7)
            {
                _ToggleMouse(e.key.windowID);
                return;
            }

            if (!_relative)
            {
                if (!_waitForRelease && type == SDL_EVENT_MOUSE_BUTTON_DOWN && e.button.which != SDL_TOUCH_MOUSEID &&
                    e.button.button == LEFT_MOUSE) _ClickTv(e.button);
                return;
            }

            switch (type)
            {
                case SDL_EVENT_WINDOW_FOCUS_LOST or SDL_EVENT_WINDOW_MINIMIZED or SDL_EVENT_WINDOW_HIDDEN
                    when e.window.windowID == _camera:
                    _ReleaseMouse();
                    break;
                case SDL_EVENT_MOUSE_MOTION when !_pointer.Active && e.motion.which != SDL_TOUCH_MOUSEID &&
                    e.motion.windowID == _camera:
                    Misc.MOUSE.Motion(e.motion.xrel, e.motion.yrel);
                    break;
                case SDL_EVENT_MOUSE_BUTTON_DOWN or SDL_EVENT_MOUSE_BUTTON_UP when e.button.which != SDL_TOUCH_MOUSEID &&
                    e.button.windowID == _camera:
                    var action = Profiles[_slots.KeyboardPlayer].Mouse.Action(e.button.button);
                    Misc.MOUSE.Button(e.button.button, _ButtonMask(action), type == SDL_EVENT_MOUSE_BUTTON_DOWN);
                    break;
            }
        }

        private void _ClickTv(SDL_MouseButtonEvent button)
        {
            _Reload();
            var owner = _slots.KeyboardOwner;
            if (owner < NO_INPUT || !Profiles[owner].Mouse.Enabled || !_Focused) return;

            int width, height;
            if (!SDL_GetWindowSize(_tv, &width, &height) ||
                !TvLayout.TvAt(button.x, button.y, width, height, _mode, _expand, Gpu.Renderer.WideTv)) return;

            var result = _CaptureMouse(owner, button.windowID, fromClick: true);
            if (result is not (Notice.MouseCaptured or Notice.MouseFailed)) return;

            MenuStartup.MouseStatus(result);
        }

        private void _ToggleMouse(SDL_WindowID source)
        {
            if (_relative)
            {
                _ReleaseMouse();
                return;
            }

            _Reload();
            var owner = _slots.KeyboardOwner;
            if (owner >= NO_INPUT && Profiles[owner].Keyboard(SDL_Scancode.SDL_SCANCODE_F7) != ControlId.None) return;

            var result = _CaptureMouse(owner, source);
            const string status = "[mouse] F7: {0}";
            Log.Write(string.Format(status, result));
            MenuStartup.MouseStatus(result);
        }

        private Notice _CaptureMouse(int owner, SDL_WindowID source, bool fromClick = false)
        {
            if (owner < NO_INPUT) return Notice.MouseKeyboard;

            if (!Profiles[owner].Mouse.Enabled) return Notice.MouseDisabled;

            if (!_Focused) return Notice.MouseFocus;

            var target = SDL_GetWindowID(_tv);
            if (source != target && !(_EmbeddedTv && (uint)source == NO_INPUT)) return Notice.MouseFocus;

            var buttons = (uint)SDL_GetMouseState(null, null);
            if (fromClick) buttons = BitHelper.Without(buttons, LEFT_MOUSE);
            if (buttons != NO_INPUT) return Notice.MouseHeld;

            if (_EmbeddedTv)
            {
                if (!_pointer.Capture()) return Notice.MouseFailed;
            }
            else if (!SDL_SetWindowRelativeMouseMode(_tv, true))
            {
                const string failure = "[mouse] Cannot capture the pointer: {0}";
                Log.Write(string.Format(failure, SDL_GetError()));
                return Notice.MouseFailed;
            }

            _expand = false;
            _camera = target;
            Misc.Touch = NO_INPUT;
            Misc.MOUSE.Capture(owner, Profiles[owner].Mouse, System.Diagnostics.Stopwatch.GetTimestamp());
            _relative = true;
            return Notice.MouseCaptured;
        }

        private void _ReleaseMouse()
        {
            if (!_relative) return;

            Misc.MOUSE.Release();
            var target = SDL_GetWindowFromID(_camera);
            if (_pointer.Active) _pointer.Release();
            else if (target != null) SDL_SetWindowRelativeMouseMode(target, false);
            _relative = false;
            _waitForRelease = true;
            MenuStartup.MouseStatus(Notice.MouseReleased);
        }

        private void _UpdateMouse(bool captured)
        {
            if (MenuStartup.TakeMouseToggle() && !captured) _ToggleMouse(SDL_GetWindowID(_window));
            if (!_relative) return;

            if (!captured && Misc.MOUSE.Active && !_expand && _Focused && _camera == SDL_GetWindowID(_tv) &&
                (!_pointer.Active || _pointer.Poll(Misc.MOUSE))) return;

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
