using Boom.Launcher;
using SDL;
using static SDL.SDL_Scancode;
using static SDL.SDL_GamepadButton;
using static SDL.SDL_EventType;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class ControlTests
{
    private const int WII = 0, CRYSTAL = 1, ICE = 2;
    internal static void Profiles()
    {
        const string broken = "bad controls";
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var library = new Library(folder.FullName);
            var tv = ControlMap.Gameplay(true);
            Equal(SDL_SCANCODE_Z, tv.Key(ControlId.A));
            Equal(SDL_SCANCODE_1, tv.Key(ControlId.ZL));
            Equal(SDL_GAMEPAD_BUTTON_RIGHT_STICK, tv.Pad(ControlId.RightStick));
            var bindings = ControlMap.Gameplay(false);
            Equal(SDL_SCANCODE_X, bindings.Key(ControlId.A));
            Equal(SDL_GAMEPAD_BUTTON_RIGHT_STICK, bindings.Pad(ControlId.Expand));
            bindings.Assign(ControlId.A, SDL_SCANCODE_M);
            bindings.Assign(ControlId.B, ControlMap.LT);
            var path = library.ControlPath(Game.All[CRYSTAL]);
            bindings.Save(path);
            var restored = ControlMap.Gameplay(false);
            restored.Load(path);
            Equal(SDL_SCANCODE_M, restored.Key(ControlId.A));
            Equal(ControlId.None, restored.Keyboard(SDL_SCANCODE_X));
            Equal(ControlId.B, restored.Controller(ControlMap.LT));
            Equal(ControlId.ZL, restored.Controller(SDL_GAMEPAD_BUTTON_SOUTH));
            Equal(SDL_SCANCODE_Z, restored.Key(ControlId.B));
            Equal(false, File.Exists(library.ControlPath(Game.All[WII])));
            restored.Load(library.ControlPath(Game.All[ICE]));
            Equal(SDL_SCANCODE_X, restored.Key(ControlId.A));
            Equal(ControlId.ZL, restored.Controller(ControlMap.LT));
            File.WriteAllText(path, broken);
            restored.Load(path);
            Equal(SDL_SCANCODE_X, restored.Key(ControlId.A));
        }
        finally { folder.Delete(true); }
    }

    internal static void Edits()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var library = new Library(folder.FullName);
            var launcher = ControlMap.Launcher();
            var game = ControlMap.Gameplay(true);
            var editor = new ControlEditor(launcher, game, Game.All[WII]);
            void Key(SDL_Scancode code) => editor.Handle(code, SDL_GAMEPAD_BUTTON_INVALID, library);
            void Pad(SDL_GamepadButton button) => editor.Handle(SDL_SCANCODE_UNKNOWN, button, library);
            void Choose(ControlId action, bool pad = false) => editor.Select(Array.IndexOf(editor.Map.Actions, action), pad);
            Choose(ControlId.MoveUp);
            Key(SDL_SCANCODE_F11);
            Equal(true, editor.Capturing);
            Key(SDL_SCANCODE_D);
            Equal(SDL_SCANCODE_W, game.Key(ControlId.MoveUp));
            Key(SDL_SCANCODE_F6);
            Equal(false, editor.Capturing);
            Equal(false, File.Exists(library.ControlPath(Game.All[WII])));
            Choose(ControlId.MoveUp);
            Key(SDL_SCANCODE_D);
            Key(SDL_SCANCODE_D);
            Equal(SDL_SCANCODE_D, game.Key(ControlId.MoveUp));
            Equal(SDL_SCANCODE_W, game.Key(ControlId.MoveRight));
            Key(SDL_SCANCODE_TAB);
            Choose(ControlId.Confirm, true);
            Pad(SDL_GAMEPAD_BUTTON_SOUTH);
            Pad(SDL_GAMEPAD_BUTTON_SOUTH);
            var restored = ControlMap.Launcher();
            restored.Load(library.ControlPath(null));
            Equal(SDL_SCANCODE_RETURN, ControlMap.Navigation(restored.Controller(SDL_GAMEPAD_BUTTON_SOUTH)));
            Equal(SDL_SCANCODE_ESCAPE, ControlMap.Navigation(restored.Controller(SDL_GAMEPAD_BUTTON_EAST)));
            Key(SDL_SCANCODE_R);
            Key(SDL_SCANCODE_R);
            Equal(SDL_GAMEPAD_BUTTON_EAST, launcher.Pad(ControlId.Confirm));
            Equal(SDL_SCANCODE_D, game.Key(ControlId.MoveUp));
        }
        finally { folder.Delete(true); }
    }

    internal static void EmbeddedGamepadFocus()
    {
        if (!OperatingSystem.IsWindows()) return;

        static bool Background() => SDL3.SDL_GetHintBoolean(SDL3.SDL_HINT_JOYSTICK_ALLOW_BACKGROUND_EVENTS, false);
        var original = Background();
        using (var input = new EmbeddedGamepadInput())
        {
            input.Update(false);
            Equal(original, Background());
            input.Update(true);
            Equal(true, Background());
            input.Update(true);
            input.Update(false);
            Equal(original, Background());
            input.Update(true);
            Equal(true, Background());
        }

        Equal(original, Background());
    }

    internal static void TriggerEdges()
    {
        const short down = 21000, up = 0;
        var input = new ControlEvents();
        var e = new SDL_Event { type = (uint)SDL_EVENT_GAMEPAD_AXIS_MOTION };
        e.gaxis.axis = (byte)SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHT_TRIGGER;
        e.gaxis.value = down;
        Equal(ControlMap.RT, input.Press(e));
        Equal(SDL_GAMEPAD_BUTTON_INVALID, input.Press(e));
        e.gaxis.value = up;
        Equal(SDL_GAMEPAD_BUTTON_INVALID, input.Press(e));
        e.gaxis.value = down;
        Equal(ControlMap.RT, input.Press(e));
        input.Reset();
        Equal(ControlMap.RT, input.Press(e));
        input.Press(new SDL_Event { type = (uint)SDL_EVENT_GAMEPAD_REMOVED });
        Equal(ControlMap.RT, input.Press(e));
    }
}
