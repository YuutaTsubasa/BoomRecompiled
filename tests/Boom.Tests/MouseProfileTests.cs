using Boom.Launcher;
using SDL;
using static SDL.SDL_GamepadButton;
using static SDL.SDL_Scancode;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class MouseProfileTests
{
    private const int FIRST = 0, SECOND = 1, STEP = 1;
    private const byte LEFT = 1, RIGHT = 3, SIDE = 5;
    private const string LEGACY = "Y 9 -1", INVALID = "Mouse True 99 False Y Y Y Y Y";

    internal static void KeyboardOwner()
    {
        const string p1 = "P1", p2 = "P2", gameplay = "gameplay";
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var library = new Library(folder.FullName);
            var game = Game.All[FIRST];
            var path = library.ControlPath(game);
            var map = ControlMap.Gameplay(true);
            var local = new LocalControls(path, map);
            var editor = new ControlEditor(ControlMap.Launcher(), map, game, local);
            void Key(SDL_Scancode key) => editor.Handle(key, SDL_GAMEPAD_BUTTON_INVALID, library);
            Key(SDL_SCANCODE_M);
            Key(SDL_SCANCODE_2);
            Key(SDL_SCANCODE_RETURN);
            Key(SDL_SCANCODE_F7);
            Equal(true, editor.Status.Contains(p1, StringComparison.Ordinal));
            Equal(false, editor.OwnsKeyboard);
            Equal(true, editor.Map.Mouse.Enabled);
            local.Slots.Cycle(SECOND, STEP);
            Equal(true, editor.OwnsKeyboard);
            Key(SDL_SCANCODE_F7);
            Equal(true, editor.Status.Contains(gameplay, StringComparison.Ordinal));
            Key(SDL_SCANCODE_1);
            Equal(false, editor.OwnsKeyboard);
            Equal(true, editor.MouseHint.Contains(p2, StringComparison.Ordinal));
            Equal(false, map.Mouse.Enabled);
        }
        finally { folder.Delete(true); }
    }

    internal static void Bindings()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var library = new Library(folder.FullName);
            var game = Game.All[FIRST];
            var path = library.ControlPath(game);
            var map = ControlMap.Gameplay(true);
            var local = new LocalControls(path, map);
            var editor = new ControlEditor(ControlMap.Launcher(), map, game, local);
            void Key(SDL_Scancode key) => editor.Handle(key, SDL_GAMEPAD_BUTTON_INVALID, library);
            Key(SDL_SCANCODE_M);
            Equal(true, editor.MouseOpen);
            Equal(false, map.Mouse.Enabled);
            Equal(ControlId.Y, map.Mouse.Action(LEFT));
            Key(SDL_SCANCODE_2);
            Key(SDL_SCANCODE_RETURN);
            Key(SDL_SCANCODE_DOWN);
            Key(SDL_SCANCODE_RIGHT);
            Key(SDL_SCANCODE_DOWN);
            Key(SDL_SCANCODE_RETURN);
            void Click(byte button) => Key(editor.MouseClick(ControlEditor.MOUSE_BUTTON_ROW + button - STEP, false));
            Click(LEFT);
            Click(RIGHT);
            Click(SIDE);
            var restored = ControlMap.Gameplay(true);
            restored.Load(PlayerSlots.ControlPath(path, SECOND));
            Equal(true, restored.Mouse.Enabled);
            Equal(MouseProfile.DEFAULT + STEP, restored.Mouse.Sensitivity);
            Equal(true, restored.Mouse.InvertY);
            Equal(ControlId.X, restored.Mouse.Action(LEFT));
            Equal(ControlId.Y, restored.Mouse.Action(RIGHT));
            Equal(ControlId.Y, restored.Mouse.Action(SIDE));
            Equal(false, map.Mouse.Enabled);
            Equal(false, File.Exists(path));
            Key(SDL_SCANCODE_R);
            Key(SDL_SCANCODE_R);
            Equal(false, editor.Map.Mouse.Enabled);
            Key(SDL_SCANCODE_ESCAPE);
            Equal(false, editor.MouseOpen);
            Key(SDL_SCANCODE_PAGEUP);
            Equal(true, editor.MouseOpen);
            Key(SDL_SCANCODE_TAB);
            Key(SDL_SCANCODE_M);
            Equal(false, editor.MouseOpen);
        }
        finally { folder.Delete(true); }
    }

    internal static void Shortcut()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var library = new Library(folder.FullName);
            var game = Game.All[FIRST];
            var path = library.ControlPath(game);
            var map = ControlMap.Gameplay(true);
            var local = new LocalControls(path, map);
            var editor = new ControlEditor(ControlMap.Launcher(), map, game, local);
            void Key(SDL_Scancode key) => editor.Handle(key, SDL_GAMEPAD_BUTTON_INVALID, library);
            map.Assign(ControlId.Y, SDL_SCANCODE_F7);
            Key(SDL_SCANCODE_M);
            Key(SDL_SCANCODE_RETURN);
            Equal(false, map.Mouse.Enabled);
            Equal(ControlId.Y, map.Keyboard(SDL_SCANCODE_F7));
            map.Assign(ControlId.Y, SDL_SCANCODE_V);
            Key(SDL_SCANCODE_RETURN);
            Key(SDL_SCANCODE_ESCAPE);
            Key(SDL_SCANCODE_RETURN);
            Key(SDL_SCANCODE_F7);
            Equal(true, editor.Capturing);
            Equal(ControlId.None, map.Keyboard(SDL_SCANCODE_F7));
            File.WriteAllLines(path, [LEGACY, INVALID]);
            map.Load(path);
            Equal(SDL_SCANCODE_F, map.Key(ControlId.Y));
            Equal(false, map.Mouse.Enabled);
        }
        finally { folder.Delete(true); }
    }
}
