using SDL;
using static SDL.SDL3;
using static SDL.SDL_GamepadButton;
using static SDL.SDL_Scancode;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    internal ControlMap MenuControls { get; }
    private readonly ControlMap[] _profiles = Game.All.Select(game => ControlMap.Gameplay(game.WiiU)).ToArray();
    internal ControlMap GameControls => _profiles[_activeGame];
    private int _activeGame;
    internal ControlEditor? Editor { get; private set; }
    private const int BIND_TOP = 144, BIND_ROW = 36, KEY_LEFT = 574, PAD_LEFT = 839, BIND_WIDTH = 265;
    private const int GRID_LEFT = 176, GRID_RIGHT = PAD_LEFT + BIND_WIDTH, BIND_END = BIND_TOP + ControlEditor.PAGE_SIZE * BIND_ROW;
    private const int EDIT_HEIGHT = 46, ROW_GAP = 2, CELL_CENTER = (BIND_ROW - ROW_GAP) / HALVES;
    private const float BIND_SCALE = .82f;
    private const int COMMAND_Y = 600, COMMAND_WIDTH = 188;
    private const string CAPTURE = "Press...", UNBOUND = "-";

    internal void LoadControls(Library library)
    {
        Prompts.Choice = library.Prompts;
        MenuControls.Load(library.ControlPath(null));
        Array.ForEach(Game.Indices, index => _profiles[index].Load(library.ControlPath(Game.All[index])));
    }

    private const string ESCAPE_KEY = "Esc", ENTER_KEY = "Enter";
    internal static string KeyName(SDL_Scancode code) => code switch
    {
        SDL_SCANCODE_UNKNOWN => UNBOUND,
        SDL_SCANCODE_ESCAPE => ESCAPE_KEY,
        SDL_SCANCODE_RETURN => ENTER_KEY,
        _ => SDL_GetScancodeName(code) ?? UNBOUND
    };

    internal SDL_Scancode EditorClick(ControlEditor editor, float x, float y, int selected)
    {
        if (editor.Capturing) return SDL_SCANCODE_F6;

        if (y is >= TAB_TOP and < TAB_BOTTOM) return _ClickTab(x, y, selected);

        if (x >= PAD_LEFT && x < GRID_RIGHT && y >= BIND_TOP - BIND_ROW && y < BIND_TOP)
            return SDL_SCANCODE_P;

        if (x < GRID_LEFT || x >= GRID_RIGHT) return SDL_SCANCODE_UNKNOWN;

        if (y >= BIND_TOP && y < BIND_END)
        {
            editor.Select(editor.Page * ControlEditor.PAGE_SIZE + (int)(y - BIND_TOP) / BIND_ROW, x >= PAD_LEFT);
            return SDL_SCANCODE_UNKNOWN;
        }

        if (y < COMMAND_Y || y >= COMMAND_Y + EDIT_HEIGHT) return SDL_SCANCODE_UNKNOWN;

        return EDIT_COMMANDS[(int)(x - GRID_LEFT) / COMMAND_WIDTH].Code;
    }

    private void _DrawEditor(ControlEditor editor, int selected, bool controller)
    {
        const int profileX = 166, profileY = 27, profileSize = 25, profileWidth = 274;
        const int numberY = 61, numberSize = 18, headerY = 109, headerWidth = 170;
        const int labelInset = 19, size = 18;
        const byte shade = 238, buttonAlpha = 22;
        const string format = "Page {0} / {1}", action = "ACTION", keyboard = "KEYBOARD", padHeading = "Prompts   /   {0}";
        SDL_SetRenderViewport(_r, null);
        _Box(ORIGIN, ORIGIN, _layout.Width, _layout.Height, INK, shade);
        _Viewport(_layout.Left, _layout.Top);
        var accent = _Accent(selected);
        _Tabs(selected, controller);
        _Text(profileX, profileY, profileSize, editor.Title, accent, profileWidth, Face.BlackItalic);
        _Text(profileX, numberY, numberSize, string.Format(format, editor.Page + STEP, editor.PageCount), QUIET);
        _Text(GRID_LEFT + labelInset, headerY, size, action, QUIET, headerWidth, Face.ExtraBold, true);
        _Text(KEY_LEFT + BIND_WIDTH / HALVES, headerY, size, keyboard, QUIET, BIND_WIDTH, Face.ExtraBold);
        const int shortcutX = 30, headingX = 154, headingWidth = 200, headingInset = 6;
        const string promptKey = "P";
        var shortcut = controller ? Prompts.Label(SDL_GAMEPAD_BUTTON_LEFT_STICK) : promptKey;
        _Box(PAD_LEFT, BIND_TOP - BIND_ROW, BIND_WIDTH, BIND_ROW - ROW_GAP, WHITE, buttonAlpha);
        _Keycap(PAD_LEFT + shortcutX, BIND_TOP - BIND_ROW + CELL_CENTER, shortcut, accent, scale: BIND_SCALE);
        _Text(PAD_LEFT + headingX, BIND_TOP - BIND_ROW + headingInset, size,
            string.Format(padHeading, Prompts.Choice), accent, headingWidth, Face.ExtraBold);
        _DrawBindings(editor, accent);
        _EditorCommands(editor, controller, accent);
    }

    private void _EditorCommands(ControlEditor editor, bool controller, uint accent)
    {
        const int gap = 12, inset = 39, size = 17, captionX = 76, captionWidth = 94;
        const int hintY = 667, hintSize = 20, hintWidth = 950;
        const byte alpha = 22;
        const string change = "Change";
        Array.ForEach(COMMANDS, index =>
        {
            int x = GRID_LEFT + index * COMMAND_WIDTH;
            var command = EDIT_COMMANDS[index];
            var key = controller ? Prompts.Label(command.Pad ?? MenuControls.DefaultBack) : command.Key;
            _Box(x, COMMAND_Y, COMMAND_WIDTH - gap, EDIT_HEIGHT, WHITE, alpha);
            _Keycap(x + inset, COMMAND_Y + EDIT_HEIGHT / HALVES, key, scale: BIND_SCALE);
            _Text(x + captionX, COMMAND_Y + gap, size, command.Name, WHITE, captionWidth, Face.ExtraBold, true);
        });
        if (editor.Status.Length > 0)
        {
            _Text(CENTER_X, hintY, hintSize, editor.Status, accent, hintWidth, Face.ExtraBold);
            return;
        }

        const int moveX = 508, changeX = 700;
        _Hint(moveX, controller ? GAMEPAD_ARROWS : ARROW_KEYS, MOVE_LABEL, accent);
        _Hint(changeX, controller ? Prompts.Label(MenuControls.DefaultConfirm) : ENTER_KEY, change, accent);
    }

    private void _DrawBindings(ControlEditor editor, uint accent)
    {
        const int labelInset = 19, size = 18, labelWidth = 355, rowInset = 6;
        const byte selectedAlpha = 43, idleAlpha = 13;
        var start = editor.Page * ControlEditor.PAGE_SIZE;
        Array.ForEach(editor.Map.Actions[start..Math.Min(start + ControlEditor.PAGE_SIZE, editor.Map.Actions.Length)], id =>
        {
            var row = Array.IndexOf(editor.Map.Actions, id);
            var y = BIND_TOP + (row - start) * BIND_ROW;
            var active = row == editor.Row;
            var binding = editor.Map[id];
            _Box(GRID_LEFT, y, GRID_RIGHT - GRID_LEFT, BIND_ROW - ROW_GAP, WHITE, active ? selectedAlpha : idleAlpha);
            _Text(GRID_LEFT + labelInset, y + rowInset, size, binding.Name, active ? accent : WHITE, labelWidth, Face.ExtraBold, true);
            void Cell(int x, bool pad, string? name)
            {
                var focus = active && pad == editor.Pad;
                int center = x + BIND_WIDTH / HALVES;
                if (focus) _Box(x, y, BIND_WIDTH, BIND_ROW - ROW_GAP, accent);
                var capturing = focus && editor.Capturing;
                if (capturing || name == null)
                {
                    _Text(center, y + rowInset, size, capturing ? CAPTURE : UNBOUND,
                        focus ? INK : QUIET, BIND_WIDTH - size, Face.ExtraBold);
                    return;
                }

                _Keycap(center, y + CELL_CENTER, name, focus ? INK : WHITE, focus ? accent : INK, BIND_SCALE, BIND_WIDTH);
            }

            var button = editor.Map.Pad(id);
            Cell(KEY_LEFT, false, binding.Key == SDL_SCANCODE_UNKNOWN ? null : KeyName(binding.Key));
            Cell(PAD_LEFT, true, button == SDL_GAMEPAD_BUTTON_INVALID ? null : Prompts.Label(button));
        });
    }

    private static readonly (SDL_Scancode Code, string Key, SDL_GamepadButton? Pad, string Name)[] EDIT_COMMANDS =
    [
        (SDL_SCANCODE_TAB, "Tab", SDL_GAMEPAD_BUTTON_NORTH, "Profile"),
        (SDL_SCANCODE_PAGEUP, "PgUp", ControlMap.LT, "Previous"),
        (SDL_SCANCODE_PAGEDOWN, "PgDn", ControlMap.RT, "Next"),
        (SDL_SCANCODE_R, "R", SDL_GAMEPAD_BUTTON_WEST, "Reset"),
        (SDL_SCANCODE_ESCAPE, ESCAPE_KEY, null, "Back")
    ];
    private static readonly int[] COMMANDS = Enumerable.Range(ORIGIN, EDIT_COMMANDS.Length).ToArray();
}
