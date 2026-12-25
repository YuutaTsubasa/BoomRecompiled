using SDL;
using static SDL.SDL_EventType;
using static SDL.SDL_GamepadButton;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class MenuTests
{
    private const ulong DOWN = 1000, SECOND = 1050, HELD = 1250, UP = 1300, RELEASED = 1500;
    internal static void PickerShortcut()
    {
        var input = new SettingsShortcut();
        var e = new SDL_Event { type = (uint)SDL_EVENT_KEY_DOWN };
        e.key.scancode = SDL_Scancode.SDL_SCANCODE_F1;
        Equal(true, input.Handle(e, false, out _));
        e.key.repeat = true;
        Equal(false, input.Handle(e, true, out _));
        e.key.repeat = false;
        e.key.scancode = SDL_Scancode.SDL_SCANCODE_ESCAPE;
        Equal(false, input.Handle(e, false, out _));

        bool Button(uint pad, SDL_GamepadButton button, bool inMenu)
        {
            var press = new SDL_Event { type = (uint)SDL_EVENT_GAMEPAD_BUTTON_DOWN };
            press.gbutton.which = (SDL_JoystickID)pad;
            press.gbutton.button = (byte)button;
            return input.Handle(press, inMenu, out _);
        }

        const uint one = 1, two = 2;
        Equal(false, Button(one, SDL_GAMEPAD_BUTTON_LEFT_STICK, false));
        Equal(false, Button(two, SDL_GAMEPAD_BUTTON_RIGHT_STICK, false));
        Equal(true, Button(one, SDL_GAMEPAD_BUTTON_RIGHT_STICK, false));
        input.Reset();
        Equal(false, Button(one, SDL_GAMEPAD_BUTTON_RIGHT_STICK, true));
        Equal(true, Button(one, SDL_GAMEPAD_BUTTON_LEFT_STICK, true));
    }

    internal static void StickChords()
    {
        void Both(bool left, bool open)
        {
            var pad = new StickPress();
            Equal(false, pad.Change(left, true, DOWN, open, out _));
            Equal(false, pad.Pressed(left, SECOND));
            Equal(true, pad.Change(!left, true, SECOND, open, out _));
            Equal(false, pad.Change(!left, true, HELD, !open, out _));
            Equal(false, pad.Pressed(left, HELD));
            Equal(false, pad.Pressed(!left, HELD));
            Equal(false, pad.Change(left, false, HELD, !open, out var first));
            Equal(false, pad.Change(!left, true, HELD, !open, out _));
            Equal(false, pad.Change(!left, false, UP, !open, out var last));
            Equal(false, first || last);
        }

        Both(true, true);
        Both(false, true);
        Both(true, false);
        Both(false, false);
    }

    internal static void SeparateSticks()
    {
        var pad = new StickPress();
        var other = new StickPress();
        Equal(false, pad.Change(true, true, DOWN, false, out _));
        Equal(false, other.Change(false, true, DOWN, false, out _));
        Equal(true, pad.Pressed(true, HELD));
        Equal(true, other.Pressed(false, HELD));
        Equal(false, other.Change(false, false, UP, false, out var expand));
        Equal(true, expand);
        Equal(false, pad.Change(true, false, UP, false, out _));
        Equal(false, pad.Pressed(true, UP));
        Equal(false, pad.Change(true, true, UP, false, out _));
        Equal(false, pad.Change(true, false, UP, false, out _));
        Equal(true, pad.Pressed(true, UP));
        Equal(false, pad.Pressed(true, RELEASED));
    }
}
