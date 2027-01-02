using SDL;
using static SDL.SDL3;
using static SDL.SDL_GamepadButton;
using static SDL.SDL_Scancode;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    internal ControlMap MenuControls { get; }
    private readonly ControlMap[] _profiles = Game.All.Select(game => ControlMap.Gameplay(game.WiiU)).ToArray();
    private LocalControls? _local;
    private LocalControls? _currentLocal => _activeGame == LYRIC_INDEX ? _local : null;
    private ControlMap GameControls => Editor is { GuideOpen: true } guide
        ? guide.Map
        : _currentLocal is { } local
            ? local[local.Slots.KeyboardPlayer]
            : _profiles[_activeGame];
    private int _activeGame;
    internal ControlEditor? Editor { get; private set; }
    private const int BIND_TOP = 144, BIND_ROW = 36, KEY_LEFT = 574, PAD_LEFT = 839, BIND_WIDTH = 265;
    private const int GRID_LEFT = 176, GRID_RIGHT = PAD_LEFT + BIND_WIDTH;
    private const int PLAYER_TOP = 96, PLAYER_HEIGHT = 41, PLAYER_SPACE = 44;
    private const int PLAYER_LEFT = 240, PLAYER_WIDTH = 82, DEVICE_LEFT = 744, DEVICE_INSET = 21;
    private const int EDIT_HEIGHT = 46, ROW_GAP = 2, CELL_CENTER = (BIND_ROW - ROW_GAP) / HALVES;
    private const int BIND_SIZE = 18, BIND_INSET = 6;
    private const float BIND_SCALE = .82f;
    private const int GUIDE_KEY_X = 285, GUIDE_HIT_LEFT = 232, GUIDE_HIT_RIGHT = 430;
    private const string GUIDE_LABEL = "Guide", GUIDE_KEY = "G";
    private const int COMMAND_Y = 600, COMMAND_WIDTH = 188;
    private const string CAPTURE = "Press...", UNBOUND = "-";

    internal void LoadControls(Library library)
    {
        Prompts.Choice = library.Prompts;
        MenuControls.Load(library.ControlPath(null));
        Array.ForEach(Game.Indices, index => _profiles[index].Load(library.ControlPath(Game.All[index])));
        _local = new LocalControls(library.ControlPath(Game.All[LYRIC_INDEX]), _profiles[LYRIC_INDEX]);
    }

    internal void ObserveDevice(SDL_Event e)
    {
        Prompts.ObserveDevice(e);
        if ((SDL_EventType)e.type is not (SDL_EventType.SDL_EVENT_GAMEPAD_ADDED or SDL_EventType.SDL_EVENT_GAMEPAD_REMOVED
            or SDL_EventType.SDL_EVENT_GAMEPAD_REMAPPED)) return;

        _local?.Slots.Refresh();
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

        if (x is >= ORIGIN and < CLIP_WIDTH && y is >= ORIGIN and < TAB_BOTTOM) return SDL_SCANCODE_ESCAPE;

        if (y is >= TAB_TOP and < TAB_BOTTOM) return _ClickTab(x, y, selected);

        if (editor.GuideOpen) return SDL_SCANCODE_ESCAPE;

        if (editor.CanShowGuide && editor.Status.Length == ORIGIN && y >= FOOTER && x is >= GUIDE_HIT_LEFT and < GUIDE_HIT_RIGHT) return SDL_SCANCODE_G;

        return _BindingClick(editor, x, y);
    }

    private static SDL_Scancode _BindingClick(ControlEditor editor, float x, float y)
    {
        if (x < GRID_LEFT || x >= GRID_RIGHT) return SDL_SCANCODE_UNKNOWN;

        if (editor.ShowPlayers && y is >= PLAYER_TOP and < PLAYER_TOP + PLAYER_HEIGHT) return _PlayerClick(x);

        var top = _BindingTop(editor);
        if (y >= top - BIND_ROW && y < top) return _HeaderClick(editor, x);

        if (y >= top && y < top + editor.PageSize * BIND_ROW)
            return _RowClick(editor, x, (int)(y - top) / BIND_ROW);

        if (y < COMMAND_Y || y >= COMMAND_Y + EDIT_HEIGHT) return SDL_SCANCODE_UNKNOWN;

        return EDIT_COMMANDS[(int)(x - GRID_LEFT) / COMMAND_WIDTH].Code;
    }

    private static SDL_Scancode _PlayerClick(float x)
    {
        if (x < PLAYER_LEFT) return SDL_SCANCODE_C;

        if (x < PLAYER_LEFT + PLAYER_WIDTH * PlayerSlots.COUNT)
            return (SDL_Scancode)((int)SDL_SCANCODE_1 + (int)(x - PLAYER_LEFT) / PLAYER_WIDTH);

        if (x < KEY_LEFT) return SDL_SCANCODE_UNKNOWN;

        return x >= DEVICE_LEFT && x < DEVICE_LEFT + DEVICE_INSET * HALVES ? SDL_SCANCODE_A : SDL_SCANCODE_D;
    }

    private static SDL_Scancode _HeaderClick(ControlEditor editor, float x)
    {
        if (editor.ShowPlayers && x is >= MOUSE_TAB and < KEY_LEFT) return SDL_SCANCODE_M;

        return !editor.MouseOpen && x >= PAD_LEFT ? SDL_SCANCODE_P : SDL_SCANCODE_UNKNOWN;
    }

    private static SDL_Scancode _RowClick(ControlEditor editor, float x, int row)
    {
        if (editor.MouseOpen) return editor.MouseClick(row, x >= KEY_LEFT && x < PAD_LEFT);

        editor.Select(editor.Page * editor.PageSize + row, x >= PAD_LEFT);
        return SDL_SCANCODE_UNKNOWN;
    }

    private static int _BindingTop(ControlEditor editor) => BIND_TOP + (editor.ShowPlayers ? PLAYER_SPACE : ORIGIN);

    private static readonly int[] PLAYERS = Enumerable.Range(ORIGIN, PlayerSlots.COUNT).ToArray();
    private void _DrawPlayers(ControlEditor editor, bool controller, uint accent)
    {
        const int size = 18, gap = 4, inset = 9, shortcutX = 32, deviceX = 48, labelX = 96, labelWidth = 78;
        const int center = PLAYER_TOP + PLAYER_HEIGHT / HALVES, middle = (DEVICE_LEFT + GRID_RIGHT) / HALVES;
        const int nameWidth = GRID_RIGHT - DEVICE_LEFT - DEVICE_INSET * 3;
        const byte alpha = 22;
        const string playerLabel = "P{0}", playerKey = "C", deviceKey = "D", device = "Device";
        _Keycap(GRID_LEFT + shortcutX, center, controller ? Prompts.Label(SDL_GAMEPAD_BUTTON_RIGHT_STICK) : playerKey, accent, scale: BIND_SCALE);
        Array.ForEach(PLAYERS, player =>
        {
            var x = PLAYER_LEFT + player * PLAYER_WIDTH;
            var active = player == editor.Player;
            _Box(x, PLAYER_TOP, PLAYER_WIDTH - gap, PLAYER_HEIGHT, active ? accent : WHITE, active ? (byte)OPAQUE : alpha);
            _Text(x + (PLAYER_WIDTH - gap) / HALVES, PLAYER_TOP + inset, size, string.Format(playerLabel, player + STEP), active ? INK : WHITE,
                PLAYER_WIDTH - gap, Face.BlackItalic);
        });

        _Box(KEY_LEFT, PLAYER_TOP, GRID_RIGHT - KEY_LEFT, PLAYER_HEIGHT, WHITE, alpha);
        _Keycap(KEY_LEFT + deviceX, center, controller ? Prompts.Label(SDL_GAMEPAD_BUTTON_START) : deviceKey, accent, scale: BIND_SCALE);
        _Text(KEY_LEFT + labelX, PLAYER_TOP + inset, size, device, QUIET, labelWidth, Face.ExtraBold, true);
        _Chevron(DEVICE_LEFT + DEVICE_INSET, center, -ADVANCE, accent);
        _Text(middle, PLAYER_TOP + inset, size, editor.Device, WHITE, nameWidth, Face.ExtraBold);
        _Chevron(GRID_RIGHT - DEVICE_INSET, center, ADVANCE, accent);
    }

    private void _DrawEditor(ControlEditor editor, int selected, GameFiles? files, bool controller)
    {
        const int profileX = 166, profileY = 27, profileSize = 25, profileWidth = 274;
        const int numberY = 61, numberSize = 18, logoTop = 9, logoHeight = 46;
        const byte shade = 238;
        const string format = "Page {0} / {1}";
        SDL_SetRenderViewport(_r, null);
        _Box(ORIGIN, ORIGIN, _layout.Width, _layout.Height, INK, shade);
        _Viewport(_layout.Left, _layout.Top);
        var accent = _Accent(selected);
        _Tabs(selected, controller);
        var title = new SDL_FRect { x = profileX - profileWidth / HALVES, y = logoTop, w = profileWidth, h = logoHeight };
        if (editor.Menu || !_DrawHeadingArt(selected, files, title, centered: true))
            _Text(profileX, profileY, profileSize, editor.Title, accent, profileWidth, Face.BlackItalic);
        if (editor.GuideOpen)
        {
            _DrawGuide(selected, controller, accent);
            return;
        }

        _Text(profileX, numberY, numberSize, string.Format(format, editor.Page + STEP, editor.PageCount), QUIET);
        if (editor.ShowPlayers) _DrawPlayers(editor, controller, accent);
        var top = _BindingTop(editor) - BIND_ROW;
        if (editor.ShowPlayers) _MouseTab(editor, top, accent);
        if (editor.MouseOpen) _MousePage(editor, top, accent);
        else _BindingPage(editor, controller, top, accent);
        _EditorCommands(editor, controller, accent);
    }

    private void _DrawGuide(int selected, bool controller, uint accent)
    {
        const int titleY = 144, guideTop = 210, backOffset = 88;
        _Text(CENTER_X, titleY, SUBTITLE_SIZE, CONTROLS_HEADING, accent, GUIDE_WIDTH, Face.BlackItalic);
        _Viewport(_layout.Left + CENTER_X - GUIDE_X - GUIDE_WIDTH / HALVES, _layout.Top + guideTop - GUIDE_Y);
        _Controls(selected, controller);
        _Viewport(_layout.Left, _layout.Top);
        _Hint(CENTER_X - backOffset, controller ? Prompts.Label(MenuControls.DefaultBack) : ESCAPE_KEY, BACK_LABEL, accent);
    }

    private void _BindingPage(ControlEditor editor, bool controller, int top, uint accent)
    {
        const int labelInset = 19, size = 18, headerWidth = 170;
        const byte buttonAlpha = 22;
        const string action = "ACTION", keyboard = "KEYBOARD", padHeading = "Prompts   /   {0}";
        var headerY = top + STEP;
        _Text(GRID_LEFT + labelInset, headerY, size, action, QUIET, headerWidth, Face.ExtraBold, true);
        _Text(KEY_LEFT + BIND_WIDTH / HALVES, headerY, size, keyboard, QUIET, BIND_WIDTH, Face.ExtraBold);
        const int shortcutX = 30, headingX = 154, headingWidth = 200, headingInset = 6;
        const string promptKey = "P";
        var shortcut = controller ? Prompts.Label(SDL_GAMEPAD_BUTTON_LEFT_STICK) : promptKey;
        _Box(PAD_LEFT, top, BIND_WIDTH, BIND_ROW - ROW_GAP, WHITE, buttonAlpha);
        _Keycap(PAD_LEFT + shortcutX, top + CELL_CENTER, shortcut, accent, scale: BIND_SCALE);
        _Text(PAD_LEFT + headingX, top + headingInset, size,
            string.Format(padHeading, editor.Choice(Prompts)), accent, headingWidth, Face.ExtraBold);
        _DrawBindings(editor, accent);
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
            var caption = command.Code == SDL_SCANCODE_ESCAPE ? _BackCaption() : command.Name;
            _Text(x + captionX, COMMAND_Y + gap, size, caption, WHITE, captionWidth, Face.ExtraBold, true);
        });
        if (editor.Status.Length > 0)
        {
            _Text(CENTER_X, hintY, hintSize, editor.Status, accent, hintWidth, Face.ExtraBold);
            return;
        }

        const int moveX = 508, changeX = 700;
        if (editor.CanShowGuide)
            _Hint(GUIDE_KEY_X, controller ? Prompts.Label(SDL_GAMEPAD_BUTTON_BACK) : GUIDE_KEY, GUIDE_LABEL, accent);
        _Hint(moveX, controller ? GAMEPAD_ARROWS : ARROW_KEYS, MOVE_LABEL, accent);
        _Hint(changeX, controller ? Prompts.Label(MenuControls.DefaultConfirm) : ENTER_KEY, change, accent);
    }

    private void _DrawBindings(ControlEditor editor, uint accent)
    {
        const int labelInset = 19, labelWidth = 355;
        const byte selectedAlpha = 43, idleAlpha = 13;
        var start = editor.Page * editor.PageSize;
        var style = editor.Style(Prompts);
        Array.ForEach(editor.Map.Actions[start..Math.Min(start + editor.PageSize, editor.Map.Actions.Length)], id =>
        {
            var row = Array.IndexOf(editor.Map.Actions, id);
            var y = _BindingTop(editor) + (row - start) * BIND_ROW;
            var active = row == editor.Row;
            var binding = editor.Map[id];
            _Box(GRID_LEFT, y, GRID_RIGHT - GRID_LEFT, BIND_ROW - ROW_GAP, WHITE, active ? selectedAlpha : idleAlpha);
            _Text(GRID_LEFT + labelInset, y + BIND_INSET, BIND_SIZE, binding.Name, active ? accent : WHITE, labelWidth, Face.ExtraBold, true);
            var button = editor.Map.Pad(id);
            var keyName = binding.Key == SDL_SCANCODE_UNKNOWN ? null : KeyName(binding.Key);
            var padName = button == SDL_GAMEPAD_BUTTON_INVALID ? null : ButtonPrompts.Label(button, style);
            _DrawBindingCell(KEY_LEFT, y, keyName, active && !editor.Pad, editor.Capturing, accent, style);
            _DrawBindingCell(PAD_LEFT, y, padName, active && editor.Pad, editor.Capturing, accent, style);
        });
    }

    private void _DrawBindingCell(int x, int y, string? name, bool focus, bool capturing, uint accent, PromptStyle style)
    {
        int center = x + BIND_WIDTH / HALVES;
        if (focus) _Box(x, y, BIND_WIDTH, BIND_ROW - ROW_GAP, accent);
        var listening = focus && capturing;
        if (listening || name == null)
        {
            _Text(center, y + BIND_INSET, BIND_SIZE, listening ? CAPTURE : UNBOUND,
                focus ? INK : QUIET, BIND_WIDTH - BIND_SIZE, Face.ExtraBold);
            return;
        }

        _Keycap(center, y + CELL_CENTER, name, focus ? INK : WHITE, focus ? accent : INK, BIND_SCALE, BIND_WIDTH, style);
    }

    private static readonly (SDL_Scancode Code, string Key, SDL_GamepadButton? Pad, string Name)[] EDIT_COMMANDS =
    [
        (SDL_SCANCODE_TAB, "Tab", SDL_GAMEPAD_BUTTON_NORTH, "Profile"),
        (SDL_SCANCODE_PAGEUP, "PgUp", ControlMap.LT, "Previous"),
        (SDL_SCANCODE_PAGEDOWN, "PgDn", ControlMap.RT, "Next"),
        (SDL_SCANCODE_R, "R", SDL_GAMEPAD_BUTTON_WEST, "Reset"),
        (SDL_SCANCODE_ESCAPE, ESCAPE_KEY, null, BACK_LABEL)
    ];
    private static readonly int[] COMMANDS = Enumerable.Range(ORIGIN, EDIT_COMMANDS.Length).ToArray();
}
