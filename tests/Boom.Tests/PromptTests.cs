using Boom.Launcher;
using SDL;
using static Boom.Tests.Check;
using static SDL.SDL_GamepadButton;
using static SDL.SDL_GamepadType;

namespace Boom.Tests;

internal static class PromptTests
{
    internal static void PhysicalButtons()
    {
        var prompts = new ButtonPrompts();
        const uint first = 1, second = 2;
        var xbox = (SDL_JoystickID)first;
        var ps = (SDL_JoystickID)second;
        var menu = ControlMap.Launcher();
        var game = ControlMap.Gameplay(true);

        Equal("A", prompts.Label(menu.Pad(ControlId.Confirm)));
        prompts.Connect(xbox, SDL_GAMEPAD_TYPE_XBOXONE);
        prompts.Connect(ps, SDL_GAMEPAD_TYPE_PS5);
        Equal("B", prompts.Label(menu.Pad(ControlId.Confirm)));
        prompts.Activate(ps);
        Equal("Circle", prompts.Label(game.Pad(ControlId.A)));
        game.Assign(ControlId.A, SDL_GAMEPAD_BUTTON_SOUTH);
        Equal("Cross", prompts.Label(game.Pad(ControlId.A)));
        Equal("Circle", prompts.Label(game.Pad(ControlId.B)));
        Equal("L2", prompts.Label(game.Pad(ControlId.ZL)));
        prompts.Choice = PromptStyle.Xbox;
        Equal("A", prompts.Label(game.Pad(ControlId.A)));
        Equal("LT", prompts.Label(game.Pad(ControlId.ZL)));
        Equal(SDL_GAMEPAD_BUTTON_SOUTH, game.Pad(ControlId.A));
        prompts.Choice = PromptStyle.Auto;
        prompts.Disconnect(ps);
        Equal("B", prompts.Label(menu.Pad(ControlId.Confirm)));
        prompts.Disconnect(xbox);
        Equal(PromptStyle.Nintendo, prompts.Style);
    }
}
