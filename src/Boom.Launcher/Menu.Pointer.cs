using SDL;
using static SDL.SDL3;

namespace Boom.Launcher;

internal static unsafe partial class Program
{
    private sealed partial class Menu
    {
        private void _EditControls(ControlEditor editor, SDL_Event e, SDL_Scancode key, SDL_GamepadButton button)
        {
            if ((SDL_EventType)e.type == SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN && e.button.button == SDL_BUTTON_LEFT)
            {
                _controller = false;
                SDL_ConvertEventToRenderCoordinates(renderer, &e);
                var pointer = view.Pointer(e.button.x, e.button.y);
                key = view.EditorClick(editor, pointer.X, pointer.Y, _selected);
                if (view.Editor != editor) return;
            }

            if (!editor.Capturing)
            {
                var action = button == SDL_GamepadButton.SDL_GAMEPAD_BUTTON_INVALID
                    ? ControlEditor.NAVIGATION.Keyboard(key) : ControlEditor.NAVIGATION.Controller(button);
                if (action is ControlId.Previous or ControlId.Next)
                {
                    view.Navigate(ControlMap.Navigation(action), ref _selected, out _);
                    return;
                }
            }

            if (!editor.Capturing && !editor.GuideOpen && !editor.MouseOpen && (key == SDL_Scancode.SDL_SCANCODE_P ||
                button == SDL_GamepadButton.SDL_GAMEPAD_BUTTON_LEFT_STICK))
            {
                editor.CycleStyle(view.Prompts, library);
                return;
            }

            if (!editor.Handle(key, button, library)) return;

            view.Open(Page.Settings);
        }

        private SDL_Scancode _Pointer(SDL_Event e, SDL_EventType type)
        {
            if (type == SDL_EventType.SDL_EVENT_MOUSE_WHEEL && view.Extras is { Current: ExtraSection.Improvement })
            {
                int lines = e.wheel.integer_y;
                if (e.wheel.direction == SDL_MouseWheelDirection.SDL_MOUSEWHEEL_FLIPPED) lines = -lines;
                SDL_ConvertEventToRenderCoordinates(renderer, &e);
                var point = view.Pointer(e.wheel.mouse_x, e.wheel.mouse_y);
                if (view.ScrollImprovements(point.X, point.Y, -lines)) _controller = false;
                return SDL_Scancode.SDL_SCANCODE_UNKNOWN;
            }

            if (type == SDL_EventType.SDL_EVENT_MOUSE_MOTION)
            {
                SDL_ConvertEventToRenderCoordinates(renderer, &e);
                var (x, y) = view.Pointer(e.motion.x, e.motion.y);
                view.Hover(x, y, _selected);
            }

            if (type == SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN && e.button.button == SDL_BUTTON_LEFT)
            {
                _controller = false;
                _message = EMPTY_MESSAGE;
                SDL_ConvertEventToRenderCoordinates(renderer, &e);
                (e.button.x, e.button.y) = view.Pointer(e.button.x, e.button.y);
                return _Click(e.button.x, e.button.y);
            }

            return SDL_Scancode.SDL_SCANCODE_UNKNOWN;
        }

        private SDL_Scancode _Click(float x, float y)
        {
            var layouts = Game.Layouts;
            if (view.ConfirmLeave) return view.ConfirmClick(x, y, _selected);

            if (view.ClickLayout(x, y, layouts) is not { } layout) return view.Click(x, y, ref _selected);

            if (layout != _layouts[_selected]) _ApplySetting(MenuAction.Layout, (int)layout - (int)_layouts[_selected]);
            return SDL_Scancode.SDL_SCANCODE_UNKNOWN;
        }
    }
}
