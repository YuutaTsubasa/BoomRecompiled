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
        const string profile = "rol.controls", twinsProfile = "twins.controls";
        const string twinName = "Twin", otherName = "Other";
        const string firstIdentity = "a", secondIdentity = "b", thirdIdentity = "c";
        const string automatic = "Auto", disabled = "Disabled", playStation = "PlayStation", offline = "Disconnected";
        const uint firstId = 12, secondId = 21, thirdId = 27, reconnectId = 41;
        const int playerOne = 0, playerTwo = 1, playerThree = 2, playerFour = 3, unassigned = -1;
        const int next = 1, previous = -1;
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, profile);
            var first = new LocalPad((SDL_JoystickID)firstId, twinName, SDL_GAMEPAD_TYPE_PS5, firstIdentity);
            var second = first with { Id = (SDL_JoystickID)secondId, Identity = secondIdentity };
            var third = new LocalPad((SDL_JoystickID)thirdId, otherName, SDL_GAMEPAD_TYPE_XBOXONE, thirdIdentity);
            LocalPad[] connected = [first, second, third];
            PlayerSlots Load() => PlayerSlots.Load(path, () => connected);
            var slots = Load();
            Equal(automatic, slots.Label(playerOne));
            Equal(disabled, slots.Label(playerTwo));
            Equal(playerOne, slots.KeyboardOwner);
            Equal(playerOne, slots.Owner(first.Id));
            Equal(playerOne, slots.Owner(second.Id));
            slots.Cycle(playerTwo, next);
            Equal(playerTwo, slots.KeyboardOwner);
            slots.Cycle(playerThree, next);
            slots.Cycle(playerFour, next);
            Equal(playerThree, slots.Owner(first.Id));
            Equal(playerFour, slots.Owner(second.Id));
            Equal(false, slots.Label(playerThree) == slots.Label(playerFour));
            Equal(playerOne, slots.Owner(third.Id));
            slots.Cycle(playerOne, next);
            Equal(SDL_GAMEPAD_TYPE_XBOXONE, slots.GamepadType(playerOne));
            slots.SetPrompt(playerThree, playStation);
            slots = Load();
            Equal(playStation, slots.Prompt(playerThree));
            Equal(null, slots.Prompt(playerOne));
            Equal(playerTwo, slots.KeyboardOwner);
            connected = [second, third];
            slots.Refresh();
            Equal(offline, slots.Label(playerThree));
            Equal(playerFour, slots.Owner(second.Id));
            var reconnected = first with { Id = (SDL_JoystickID)reconnectId };
            connected = [second, third, reconnected];
            slots = Load();
            Equal(playerThree, slots.Owner(reconnected.Id));
            Equal(playerFour, slots.Owner(second.Id));
            slots.Cycle(playerThree, previous);
            Equal(disabled, slots.Label(playerThree));
            Equal(unassigned, slots.Owner(reconnected.Id));
            Equal(path, PlayerSlots.ControlPath(path, playerOne));

            VerifyIdenticalPadsKeepOwnersAfterReload();

            void VerifyIdenticalPadsKeepOwnersAfterReload()
            {
                var secondTwin = second with { Identity = first.Identity };
                LocalPad[] twinsConnected = [first, secondTwin];
                var twins = PlayerSlots.Load(Path.Combine(folder.FullName, twinsProfile), () => twinsConnected);
                twins.Cycle(playerTwo, previous);
                twins.Cycle(playerThree, previous);
                Equal(playerThree, twins.Owner(first.Id));
                Equal(playerTwo, twins.Owner(second.Id));
                twinsConnected = [secondTwin];
                twins.Refresh();
                twins.Reload();
                Equal(playerTwo, twins.Owner(second.Id));
                twinsConnected = [secondTwin, reconnected];
                twins.Refresh();
                Equal(playerThree, twins.Owner(reconnected.Id));
            }

            var launcher = ControlMap.Launcher();
            var map = ControlMap.Gameplay(true);
            var library = new Library(folder.FullName);
            var game = Game.All.First();
            var local = new LocalControls(library.ControlPath(game), map);
            var editor = new ControlEditor(launcher, map, game, local);
            bool Press(SDL_Scancode key) => editor.Handle(key, SDL_GAMEPAD_BUTTON_INVALID, library);
            Press(SDL_SCANCODE_2);
            Equal(playerTwo, editor.Player);
            var prompts = new ButtonPrompts();
            editor.CycleStyle(prompts, library);
            Equal(PromptStyle.Nintendo, editor.Choice(prompts));
            Equal(PromptStyle.Auto, prompts.Choice);
            Press(SDL_SCANCODE_RETURN);
            Press(SDL_SCANCODE_K);
            Equal(SDL_SCANCODE_K, local[playerTwo].Key(ControlId.MoveUp));
            Equal(SDL_SCANCODE_W, map.Key(ControlId.MoveUp));
            var saved = ControlMap.Gameplay(true);
            saved.Load(PlayerSlots.ControlPath(library.ControlPath(game), playerTwo));
            Equal(SDL_SCANCODE_K, saved.Key(ControlId.MoveUp));
            Press(SDL_SCANCODE_TAB);
            Equal(false, editor.ShowPlayers);
            Equal(launcher, editor.Map);
            Press(SDL_SCANCODE_TAB);
            editor.Handle(SDL_SCANCODE_UNKNOWN, SDL_GAMEPAD_BUTTON_RIGHT_STICK, library);
            Equal(playerThree, editor.Player);
            Equal(PromptStyle.Auto, editor.Choice(prompts));
            Equal(SDL_SCANCODE_W, editor.Map.Key(ControlId.MoveUp));
        }
        finally { folder.Delete(true); }
    }
}
