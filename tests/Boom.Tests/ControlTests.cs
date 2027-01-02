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
            Key(SDL_SCANCODE_G);
            Equal(true, editor.GuideOpen);
            Key(SDL_SCANCODE_R);
            Key(SDL_SCANCODE_RETURN);
            Equal(false, editor.GuideOpen);
            Equal(false, editor.Capturing);
            Pad(SDL_GAMEPAD_BUTTON_BACK);
            Equal(true, editor.GuideOpen);
            Key(SDL_SCANCODE_ESCAPE);
            Equal(false, editor.GuideOpen);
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
            Key(SDL_SCANCODE_G);
            Equal(false, editor.GuideOpen);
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

    internal static void StickCapture()
    {
        const short drift = 3000, held = 23000, partial = 13000;
        var input = new ControlEvents();
        var e = new SDL_Event { type = (uint)SDL_EVENT_GAMEPAD_AXIS_MOTION };
        SDL_GamepadButton Tilt(short value)
        {
            e.gaxis.value = value;
            return input.Press(e, stick: true);
        }

        e.gaxis.axis = (byte)SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTX;
        e.gaxis.value = held;
        Equal(SDL_GAMEPAD_BUTTON_INVALID, input.Press(e));
        Equal(SDL_GAMEPAD_BUTTON_INVALID, Tilt(drift));
        Equal(ControlMap.STICK_RIGHT, Tilt(held));
        Equal(SDL_GAMEPAD_BUTTON_INVALID, Tilt(partial));
        Equal(SDL_GAMEPAD_BUTTON_INVALID, Tilt(held));
        Equal(ControlMap.STICK_LEFT, Tilt(short.MinValue));
        Equal(SDL_GAMEPAD_BUTTON_INVALID, Tilt(-held));
        Equal(SDL_GAMEPAD_BUTTON_INVALID, Tilt(drift));
        Equal(ControlMap.STICK_LEFT, Tilt(-held));
        e.gaxis.axis = (byte)SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTY;
        Equal(ControlMap.STICK_UP, Tilt(-held));
        Equal(ControlMap.STICK_DOWN, Tilt(held));
        input.Press(new SDL_Event { type = (uint)SDL_EVENT_GAMEPAD_REMOVED });
        Equal(ControlMap.STICK_DOWN, Tilt(held));
        e.gaxis.axis = (byte)SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTY;
        Equal(SDL_GAMEPAD_BUTTON_INVALID, Tilt(held));
    }

    internal static void HandheldBindings()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var library = new Library(folder.FullName);
            var game = ControlMap.Gameplay(false);
            var editor = new ControlEditor(ControlMap.Launcher(), game, Game.All[CRYSTAL]);
            void Choose(ControlId action) => editor.Select(Array.IndexOf(game.Actions, action), true);
            void Pad(SDL_GamepadButton button) => editor.Handle(SDL_SCANCODE_UNKNOWN, button, library);
            Equal(false, ControlMap.Launcher().Handheld);
            Equal(false, ControlMap.Gameplay(true).Handheld);
            Equal(ControlMap.STICK_RIGHT, game.Pad(ControlId.MoveRight));
            Choose(ControlId.MoveRight);
            Pad(SDL_GAMEPAD_BUTTON_DPAD_RIGHT);
            Equal(true, editor.Capturing);
            Equal(ControlMap.STICK_RIGHT, game.Pad(ControlId.MoveRight));
            Pad(SDL_GAMEPAD_BUTTON_DPAD_RIGHT);
            Equal(false, editor.Capturing);
            Equal(ControlMap.STICK_RIGHT, game.Pad(ControlId.Right));
            Equal(SDL_GAMEPAD_BUTTON_DPAD_RIGHT, game.Pad(ControlId.MoveRight));
            Choose(ControlId.A);
            var events = new ControlEvents();
            var tilt = new SDL_Event { type = (uint)SDL_EVENT_GAMEPAD_AXIS_MOTION };
            tilt.gaxis.axis = (byte)SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTY;
            tilt.gaxis.value = short.MinValue;
            Pad(editor.Press(events, tilt));
            Pad(editor.Press(events, tilt));
            Equal(true, editor.Capturing);
            const short centered = 0;
            tilt.gaxis.value = centered;
            Pad(editor.Press(events, tilt));
            tilt.gaxis.value = short.MinValue;
            Pad(editor.Press(events, tilt));
            Equal(false, editor.Capturing);
            game.Load(library.ControlPath(Game.All[CRYSTAL]));
            Equal(ControlMap.STICK_UP, game.Pad(ControlId.A));
            Equal(SDL_GAMEPAD_BUTTON_EAST, game.Pad(ControlId.MoveUp));
            Equal(ControlId.Right, game.Controller(ControlMap.STICK_RIGHT));
            Equal(SDL_SCANCODE_RIGHT, game.Key(ControlId.MoveRight));
            Equal(SDL_GAMEPAD_BUTTON_LEFT_STICK, game.Pad(ControlId.LeftStick));
            game.Load(library.ControlPath(Game.All[ICE]));
            Equal(ControlId.MoveRight, game.Controller(ControlMap.STICK_RIGHT));
            _OldBindings(game, library.ControlPath(Game.All[ICE]));
        }
        finally { folder.Delete(true); }
    }

    private static void _OldBindings(ControlMap game, string path)
    {
        const string legacy = "MoveUp 82 -1\nMoveDown 81 -1\nMoveLeft 80 -1\nMoveRight 79 14\nRight 15 -1\n";
        File.WriteAllText(path, legacy);
        game.Load(path);
        Equal(SDL_GAMEPAD_BUTTON_DPAD_RIGHT, game.Pad(ControlId.MoveRight));
        Equal(ControlId.Right, game.Controller(ControlMap.STICK_RIGHT));
        Equal(ControlId.MoveUp, game.Controller(ControlMap.STICK_UP));
        Equal(ControlId.MoveDown, game.Controller(ControlMap.STICK_DOWN));
        Equal(ControlId.MoveLeft, game.Controller(ControlMap.STICK_LEFT));
        Equal(legacy, File.ReadAllText(path));
        const string alternate = "MoveUp 82 1\nMoveDown 81 -1\nMoveLeft 80 -1\nMoveRight 79 -1\nA 27 -1\n";
        File.WriteAllText(path, alternate);
        game.Load(path);
        Equal(SDL_GAMEPAD_BUTTON_EAST, game.Pad(ControlId.MoveUp));
        Equal(ControlMap.STICK_UP, game.AlternateStick(ControlId.MoveUp));
        game.Assign(ControlId.A, ControlMap.STICK_UP);
        Equal(SDL_GAMEPAD_BUTTON_INVALID, game.AlternateStick(ControlId.MoveUp));
        game.Reset();
        Equal(ControlId.MoveRight, game.Controller(ControlMap.STICK_RIGHT));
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
