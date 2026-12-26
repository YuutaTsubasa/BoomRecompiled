using SDL;
using static SDL.SDL3;
using static SDL.SDL_Scancode;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    internal ControlMap MenuControls { get; } = ControlMap.Launcher();
    private readonly ControlMap[] _profiles = Game.All.Select(game => ControlMap.Gameplay(game.WiiU)).ToArray();
    internal ControlMap GameControls => _profiles[_activeGame];
    private int _activeGame;
    internal ControlEditor? Editor { get; private set; }
    private const int BIND_TOP = 144, BIND_ROW = 36, KEY_LEFT = 574, PAD_LEFT = 839, BIND_WIDTH = 265;
    private const int GRID_LEFT = 176, GRID_RIGHT = PAD_LEFT + BIND_WIDTH, BIND_END = BIND_TOP + ControlEditor.PAGE_SIZE * BIND_ROW;
    private const int EDIT_X = 1044, EDIT_Y = 33, EDIT_WIDTH = 194, EDIT_HEIGHT = 46;
    private const int COMMAND_Y = 600, COMMAND_WIDTH = 188;
    private const string F6 = "F6", CAPTURE = "Press...", UNBOUND = "-";

    internal void LoadControls(Library library)
    {
        Prompts.Choice = library.Prompts;
        MenuControls.Load(library.ControlPath(null));
        Array.ForEach(Game.Indices, index => _profiles[index].Load(library.ControlPath(Game.All[index])));
    }

    internal void OpenControls(int selected) =>
        Editor = new ControlEditor(MenuControls, _profiles[selected], Game.All[selected]);

    internal void CloseControls() => Editor = null;

    private const string ESCAPE_KEY = "Esc", ENTER_KEY = "Enter";
    internal static string KeyName(SDL_Scancode code) => code switch
    {
        SDL_SCANCODE_UNKNOWN => UNBOUND,
        SDL_SCANCODE_ESCAPE => ESCAPE_KEY,
        SDL_SCANCODE_RETURN => ENTER_KEY,
        _ => SDL_GetScancodeName(code) ?? UNBOUND
    };

    internal static bool ControlsHit(float x, float y) =>
        x >= EDIT_X && x < EDIT_X + EDIT_WIDTH && y >= EDIT_Y && y < EDIT_Y + EDIT_HEIGHT;

    private void _ControlsButton(int selected, bool controller)
    {
        const int shortcut = 47, label = 125, inset = 11, size = 19, shortcutWidth = 61, labelWidth = 99;
        const string controls = "Controls";
        var accent = _Accent(selected);
        _Brush(EDIT_X, EDIT_Y, EDIT_WIDTH, EDIT_HEIGHT, accent);
        _Text(EDIT_X + shortcut, EDIT_Y + inset, size, controller ? Prompts.Label(MenuControls.Pad(ControlId.Controls)) : F6, INK, shortcutWidth, Face.ExtraBold);
        _Text(EDIT_X + label, EDIT_Y + inset, size, controls, INK, labelWidth, Face.ExtraBold);
    }

    internal SDL_Scancode EditorClick(ControlEditor editor, float x, float y)
    {
        if (editor.Capturing) return SDL_SCANCODE_F6;

        if (x >= PAD_LEFT && x < GRID_RIGHT && y >= BIND_TOP - BIND_ROW && y < BIND_TOP)
            return SDL_SCANCODE_P;

        if (x < GRID_LEFT || x >= GRID_RIGHT) return SDL_SCANCODE_UNKNOWN;

        if (y >= BIND_TOP && y < BIND_END)
        {
            editor.Select(editor.Page * ControlEditor.PAGE_SIZE + (int)(y - BIND_TOP) / BIND_ROW, x >= PAD_LEFT);
            return SDL_SCANCODE_UNKNOWN;
        }

        if (y < COMMAND_Y || y >= COMMAND_Y + EDIT_HEIGHT) return SDL_SCANCODE_UNKNOWN;

        return COMMAND_KEYS[(int)(x - GRID_LEFT) / COMMAND_WIDTH];
    }

    private void _DrawEditor(ControlEditor editor, int selected, bool controller)
    {
        const int titleY = 40, titleSize = 38, titleWidth = 300, profileX = 760, profileY = 44, profileSize = 30, profileWidth = 405;
        const int numberX = 1050, numberY = 50, numberSize = 22, headerY = 109, headerWidth = 170;
        const int labelInset = 19, size = 18;
        const int buttonGap = 12, buttonInset = 88, buttonSize = 17, buttonPad = 28, hintY = 667, hintSize = 20, hintWidth = 950;
        const byte shade = 238, buttonAlpha = 22;
        const string title = "CONTROLS", format = "{0} / {1}", action = "ACTION", keyboard = "KEYBOARD", padHeading = "{0}   Prompts   /   {1}";
        const string padHint = "D-pad to move    /    {0} to change", keyHint = "Arrows to move    /    Enter to change";
        SDL_SetRenderViewport(_r, null);
        _Box(ORIGIN, ORIGIN, _layout.Width, _layout.Height, INK, shade);
        _Viewport(_layout.Left, _layout.Top);
        var accent = _Accent(selected);
        _Text(GRID_LEFT, titleY, titleSize, title, WHITE, titleWidth, Face.BlackItalic, true);
        _Text(profileX, profileY, profileSize, editor.Title, accent, profileWidth, Face.BlackItalic);
        _Text(numberX, numberY, numberSize, string.Format(format, editor.Page + STEP, editor.PageCount), QUIET);
        _Text(GRID_LEFT + labelInset, headerY, size, action, QUIET, headerWidth, Face.ExtraBold, true);
        _Text(KEY_LEFT + BIND_WIDTH / HALVES, headerY, size, keyboard, QUIET, BIND_WIDTH, Face.ExtraBold);
        const int rowGap = 2, rowInset = 6;
        const string promptKey = "P";
        var shortcut = controller ? Prompts.Label(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_LEFT_STICK) : promptKey;
        _Box(PAD_LEFT, BIND_TOP - BIND_ROW, BIND_WIDTH, BIND_ROW - rowGap, WHITE, buttonAlpha);
        _Text(PAD_LEFT + BIND_WIDTH / HALVES, BIND_TOP - BIND_ROW + rowInset, size,
            string.Format(padHeading, shortcut, Prompts.Choice), accent, BIND_WIDTH - size, Face.ExtraBold);
        _DrawBindings(editor, accent);
        var labels = controller ? _PadCommands() : KEY_COMMANDS;
        Array.ForEach(COMMANDS, index =>
        {
            int x = GRID_LEFT + index * COMMAND_WIDTH;
            _Box(x, COMMAND_Y, COMMAND_WIDTH - buttonGap, EDIT_HEIGHT, WHITE, buttonAlpha);
            _Text(x + buttonInset, COMMAND_Y + buttonGap, buttonSize, labels[index], WHITE, COMMAND_WIDTH - buttonPad, Face.ExtraBold);
        });
        var hint = controller ? string.Format(padHint, Prompts.Label(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_EAST)) : keyHint;
        _Text(CENTER_X, hintY, hintSize, editor.Status.Length == 0 ? hint : editor.Status, accent, hintWidth, Face.ExtraBold);
    }

    private void _DrawBindings(ControlEditor editor, uint accent)
    {
        const int labelInset = 19, size = 18, labelWidth = 355, rowGap = 2, rowInset = 6;
        const byte selectedAlpha = 43, idleAlpha = 13;
        var start = editor.Page * ControlEditor.PAGE_SIZE;
        Array.ForEach(editor.Map.Actions[start..Math.Min(start + ControlEditor.PAGE_SIZE, editor.Map.Actions.Length)], id =>
        {
            var row = Array.IndexOf(editor.Map.Actions, id);
            var y = BIND_TOP + (row - start) * BIND_ROW;
            var active = row == editor.Row;
            var binding = editor.Map[id];
            _Box(GRID_LEFT, y, GRID_RIGHT - GRID_LEFT, BIND_ROW - rowGap, WHITE, active ? selectedAlpha : idleAlpha);
            _Text(GRID_LEFT + labelInset, y + rowInset, size, binding.Name, active ? accent : WHITE, labelWidth, Face.ExtraBold, true);
            void Cell(int x, bool pad, string name)
            {
                var focus = active && pad == editor.Pad;
                if (focus) _Box(x, y, BIND_WIDTH, BIND_ROW - rowGap, accent);
                _Text(x + BIND_WIDTH / HALVES, y + rowInset, size, focus && editor.Capturing ? CAPTURE : name,
                    focus ? INK : WHITE, BIND_WIDTH - size, Face.ExtraBold);
            }

            Cell(KEY_LEFT, false, KeyName(binding.Key));
            Cell(PAD_LEFT, true, Prompts.Label(editor.Map.Pad(id)));
        });
    }

    private static readonly SDL_Scancode[] COMMAND_KEYS =
        [SDL_SCANCODE_TAB, SDL_SCANCODE_Q, SDL_SCANCODE_E, SDL_SCANCODE_R, SDL_SCANCODE_ESCAPE];
    private static readonly int[] COMMANDS = [0, 1, 2, 3, 4];
    private static readonly string[] KEY_COMMANDS = ["Tab   Profile", "Q   Previous", "E   Next", "R   Reset", "Esc   Back"];
}
