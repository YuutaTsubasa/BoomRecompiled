using Boom.Launcher;
using SDL;
using static Boom.Tests.Check;
using static SDL.SDL_GamepadType;
using static SDL.SDL_GamepadButton;
using static SDL.SDL_Scancode;

namespace Boom.Tests;

internal static class PlayerTests
{
    internal static void Assignments()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, "rol.controls");
            var first = new LocalPad((SDL_JoystickID)12, "Twin", SDL_GAMEPAD_TYPE_PS5, "a");
            var second = first with { Id = (SDL_JoystickID)21, Identity = "b" };
            var third = new LocalPad((SDL_JoystickID)27, "Other", SDL_GAMEPAD_TYPE_XBOXONE, "c");
            LocalPad[] connected = [first, second, third];
            PlayerSlots Load() => PlayerSlots.Load(path, () => connected);
            var slots = Load();
            Equal("Auto", slots.Label(0));
            Equal("Disabled", slots.Label(1));
            Equal(0, slots.KeyboardOwner);
            Equal(0, slots.Owner(first.Id));
            Equal(0, slots.Owner(second.Id));
            slots.Cycle(1, 1);
            Equal(1, slots.KeyboardOwner);
            slots.Cycle(2, 1);
            slots.Cycle(3, 1);
            Equal(2, slots.Owner(first.Id));
            Equal(3, slots.Owner(second.Id));
            Equal(false, slots.Label(2) == slots.Label(3));
            Equal(0, slots.Owner(third.Id));
            slots.Cycle(0, 1);
            Equal(SDL_GAMEPAD_TYPE_XBOXONE, slots.GamepadType(0));
            slots.SetPrompt(2, "PlayStation");
            slots = Load();
            Equal("PlayStation", slots.Prompt(2));
            Equal(null, slots.Prompt(0));
            Equal(1, slots.KeyboardOwner);
            connected = [second, third];
            slots.Refresh();
            Equal("Disconnected", slots.Label(2));
            Equal(3, slots.Owner(second.Id));
            var reconnected = first with { Id = (SDL_JoystickID)41 };
            connected = [second, third, reconnected];
            slots = Load();
            Equal(2, slots.Owner(reconnected.Id));
            Equal(3, slots.Owner(second.Id));
            slots.Cycle(2, -1);
            Equal("Disabled", slots.Label(2));
            Equal(-1, slots.Owner(reconnected.Id));
            Equal(path, PlayerSlots.ControlPath(path, 0));

            // Identical controllers without a reported serial or path must not
            // exchange owners when closing the overlay after a disconnect.
            connected = [first, second with { Identity = first.Identity }];
            var twins = PlayerSlots.Load(Path.Combine(folder.FullName, "twins.controls"), () => connected);
            twins.Cycle(1, -1);
            twins.Cycle(2, -1);
            Equal(2, twins.Owner(first.Id));
            Equal(1, twins.Owner(second.Id));
            connected = [connected[1]];
            twins.Refresh();
            twins.Reload();
            Equal(1, twins.Owner(second.Id));
            connected = [connected[0], reconnected];
            twins.Refresh();
            Equal(2, twins.Owner(reconnected.Id));

            var launcher = ControlMap.Launcher();
            var map = ControlMap.Gameplay(true);
            var library = new Library(folder.FullName);
            var local = new LocalControls(library.ControlPath(Game.All[0]), map);
            var editor = new ControlEditor(launcher, map, Game.All[0], local);
            bool Press(SDL_Scancode key) => editor.Handle(key, SDL_GAMEPAD_BUTTON_INVALID, library);
            Press(SDL_SCANCODE_2);
            Equal(1, editor.Player);
            var prompts = new ButtonPrompts();
            editor.CycleStyle(prompts, library);
            Equal(PromptStyle.Nintendo, editor.Choice(prompts));
            Equal(PromptStyle.Auto, prompts.Choice);
            Press(SDL_SCANCODE_RETURN);
            Press(SDL_SCANCODE_K);
            Equal(SDL_SCANCODE_K, local[1].Key(ControlId.MoveUp));
            Equal(SDL_SCANCODE_W, map.Key(ControlId.MoveUp));
            var saved = ControlMap.Gameplay(true);
            saved.Load(PlayerSlots.ControlPath(library.ControlPath(Game.All[0]), 1));
            Equal(SDL_SCANCODE_K, saved.Key(ControlId.MoveUp));
            Press(SDL_SCANCODE_TAB);
            Equal(false, editor.ShowPlayers);
            Equal(launcher, editor.Map);
            Press(SDL_SCANCODE_TAB);
            editor.Handle(SDL_SCANCODE_UNKNOWN, SDL_GAMEPAD_BUTTON_RIGHT_STICK, library);
            Equal(2, editor.Player);
            Equal(PromptStyle.Auto, editor.Choice(prompts));
            Equal(SDL_SCANCODE_W, editor.Map.Key(ControlId.MoveUp));
        }
        finally { folder.Delete(true); }
    }
}
