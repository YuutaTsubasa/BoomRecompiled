using Boom.Launcher;
using SDL;
using static Boom.Tests.Check;
using static SDL.SDL_GamepadButton;
using static SDL.SDL_GamepadType;

namespace Boom.Tests;

internal static class PromptTests
{
    private const string PS_CROSS = "Cross", PS_CIRCLE = "Circle", PS_LEFT_TRIGGER = "L2";
    private const string FACE_A = "A", FACE_B = "B", XBOX_LEFT_TRIGGER = "LT";

    internal static void MenuDefaults()
    {
        const int initialPage = 0, nextPage = 1;
        var prompts = new ButtonPrompts();
        var menu = ControlMap.Launcher(prompts.SouthConfirm);
        var game = ControlMap.Gameplay(false);
        const uint first = 1, second = 2;
        var xbox = (SDL_JoystickID)first;
        var ps = (SDL_JoystickID)second;
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var library = new Library(folder.FullName);
            var path = library.ControlPath(null);
            prompts.Connect(ps, SDL_GAMEPAD_TYPE_PS4);
            prompts.Connect(xbox, SDL_GAMEPAD_TYPE_XBOXONE);
            Equal(ControlId.Confirm, menu.Controller(SDL_GAMEPAD_BUTTON_SOUTH));
            Equal(ControlId.Back, menu.Controller(SDL_GAMEPAD_BUTTON_EAST));
            Equal(PS_CROSS, prompts.Label(menu.Pad(ControlId.Confirm)));
            Equal(PS_CIRCLE, prompts.Label(menu.Pad(ControlId.Back)));
            Equal(ControlId.A, game.Controller(SDL_GAMEPAD_BUTTON_EAST));
            var editor = new ControlEditor(menu, game, Game.All.First());
            bool Press(SDL_GamepadButton button) => editor.Handle(SDL_Scancode.SDL_SCANCODE_UNKNOWN, button, library);
            Equal(false, Press(ControlMap.RT));
            Equal(nextPage, editor.Page);
            Equal(false, Press(ControlMap.LT));
            Equal(initialPage, editor.Page);
            Equal(false, Press(SDL_GAMEPAD_BUTTON_SOUTH));
            Equal(true, editor.Capturing);
            Equal(false, Press(SDL_GAMEPAD_BUTTON_EAST));
            Equal(false, editor.Capturing);
            Equal(true, Press(SDL_GAMEPAD_BUTTON_EAST));

            menu.Assign(ControlId.Back, SDL_Scancode.SDL_SCANCODE_BACKSPACE);
            menu.Save(path);
            prompts.Activate(xbox);
            menu.Load(path);
            Equal(ControlId.Confirm, menu.Controller(SDL_GAMEPAD_BUTTON_SOUTH));
            Equal(ControlId.Back, menu.Controller(SDL_GAMEPAD_BUTTON_EAST));
            Equal(FACE_A, prompts.Label(menu.Pad(ControlId.Confirm)));
            Equal(FACE_B, prompts.Label(menu.Pad(ControlId.Back)));
            Equal(ControlId.B, game.Controller(SDL_GAMEPAD_BUTTON_SOUTH));
            Equal(FACE_A, prompts.Label(game.Pad(ControlId.B)));
            Equal(ControlId.Back, menu.Keyboard(SDL_Scancode.SDL_SCANCODE_BACKSPACE));
            prompts.Disconnect(xbox);
            Equal(ControlId.Confirm, menu.Controller(SDL_GAMEPAD_BUTTON_SOUTH));
            menu.Assign(ControlId.Confirm, SDL_GAMEPAD_BUTTON_EAST);
            menu.Save(path);
            menu.Reset();
            Equal(ControlId.Confirm, menu.Controller(SDL_GAMEPAD_BUTTON_SOUTH));
            menu.Load(path);
            Equal(ControlId.Confirm, menu.Controller(SDL_GAMEPAD_BUTTON_EAST));
            Equal(ControlId.Back, menu.Controller(SDL_GAMEPAD_BUTTON_SOUTH));
            menu.Reset();
            menu.Assign(ControlId.Game, SDL_GAMEPAD_BUTTON_SOUTH);
            Equal(ControlId.Confirm, menu.Controller(SDL_GAMEPAD_BUTTON_WEST));
            prompts.Disconnect(ps);
            Equal(ControlId.Game, menu.Controller(SDL_GAMEPAD_BUTTON_SOUTH));
        }
        finally { folder.Delete(true); }
    }

    internal static void PhysicalButtons()
    {
        var prompts = new ButtonPrompts();
        const uint first = 1, second = 2;
        var xbox = (SDL_JoystickID)first;
        var ps = (SDL_JoystickID)second;
        var menu = ControlMap.Launcher(prompts.SouthConfirm);
        var game = ControlMap.Gameplay(true);

        Equal(FACE_A, prompts.Label(menu.Pad(ControlId.Confirm)));
        prompts.Connect(xbox, SDL_GAMEPAD_TYPE_XBOXONE);
        prompts.Connect(ps, SDL_GAMEPAD_TYPE_PS5);
        Equal(FACE_A, prompts.Label(menu.Pad(ControlId.Confirm)));
        prompts.Activate(ps);
        Equal(PS_CIRCLE, prompts.Label(game.Pad(ControlId.A)));
        game.Assign(ControlId.A, SDL_GAMEPAD_BUTTON_SOUTH);
        Equal(PS_CROSS, prompts.Label(game.Pad(ControlId.A)));
        Equal(PS_CIRCLE, prompts.Label(game.Pad(ControlId.B)));
        Equal(PS_LEFT_TRIGGER, prompts.Label(game.Pad(ControlId.ZL)));
        prompts.Choice = PromptStyle.Xbox;
        Equal(FACE_A, prompts.Label(game.Pad(ControlId.A)));
        Equal(XBOX_LEFT_TRIGGER, prompts.Label(game.Pad(ControlId.ZL)));
        Equal(SDL_GAMEPAD_BUTTON_SOUTH, game.Pad(ControlId.A));
        prompts.Choice = PromptStyle.Auto;
        prompts.Disconnect(ps);
        Equal(FACE_A, prompts.Label(menu.Pad(ControlId.Confirm)));
        prompts.Disconnect(xbox);
        Equal(PromptStyle.Nintendo, prompts.Style);
        Equal(ControlId.Confirm, menu.Controller(SDL_GAMEPAD_BUTTON_EAST));
        prompts.Choice = PromptStyle.Xbox;
        Equal(ControlId.Confirm, menu.Controller(SDL_GAMEPAD_BUTTON_SOUTH));
        Equal(ControlId.Back, menu.Controller(SDL_GAMEPAD_BUTTON_EAST));
    }
}
