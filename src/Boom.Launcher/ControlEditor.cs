using SDL;
using static SDL.SDL_Scancode;
using static SDL.SDL_GamepadButton;

namespace Boom.Launcher;

internal sealed class LocalControls
{
    internal PlayerSlots Slots { get; }
    private readonly ControlMap[] _maps;
    internal ControlMap this[int player] => _maps[player];

    internal LocalControls(string path, ControlMap first)
    {
        Slots = PlayerSlots.Load(path);
        _maps = Enumerable.Range(0, PlayerSlots.COUNT).Select(player =>
        {
            if (player == 0) return first;

            var map = ControlMap.Gameplay(true);
            map.Load(PlayerSlots.ControlPath(path, player));
            return map;
        }).ToArray();
    }

    internal PromptStyle Choice(int player, ButtonPrompts shared) =>
        Enum.TryParse<PromptStyle>(Slots.Prompt(player), out var style) ? style : shared.Choice;

    internal PromptStyle Style(int player, ButtonPrompts shared) =>
        shared.Resolve(Choice(player, shared), Slots.GamepadType(player));
}

internal sealed class ControlEditor(ControlMap launcher, ControlMap game, Game selected, LocalControls? local = null)
{
    internal static readonly ControlMap NAVIGATION = ControlMap.Launcher();
    private const int PAGE_SIZE = 12, PLAYER_PAGE_SIZE = 11;
    private const int STEP = 1, FIRST = 0;
    private const string LAUNCHER = "Launcher";
    private const string SWAP = "Press again to swap with {0}.   F6 to cancel";
    private const string REPLACE = "Press again to remove this binding from {0}.   F6 to cancel";
    private const string RESET = "Press Reset again to restore this profile.";
    private const string KEY = "Press a key.   F6 to cancel", BUTTON = "Press a controller button or trigger.   F6 to cancel";
    private const string HANDHELD = "Press a button or trigger, or tilt the left stick.   F6 to cancel";
    private const string RESERVED = "Reserved shortcut. Try a different key or press F6 to cancel.";
    private const string SAVE_ERROR = "Could not save controls. Check folder permissions.";
    internal bool Menu { get; private set; }
    internal bool Pad { get; private set; }
    internal bool Capturing { get; private set; }
    internal int Row { get; private set; }
    internal int Player { get; private set; }
    internal bool ShowPlayers => !Menu && local != null;
    internal string Device => local?.Slots.Label(Player) ?? string.Empty;
    internal int PageSize => ShowPlayers ? PLAYER_PAGE_SIZE : PAGE_SIZE;
    private int _bindingPages => (Map.Actions.Length + PageSize - STEP) / PageSize;
    internal int Page => MouseOpen ? _bindingPages : Row / PageSize;
    internal int PageCount => _bindingPages + (ShowPlayers ? STEP : FIRST);
    internal bool GuideOpen { get; private set; }
    internal bool CanShowGuide => !Menu && !Capturing && !MouseOpen;
    internal bool MouseOpen { get; private set; }
    internal int MouseRow { get; private set; }
    internal bool OwnsKeyboard => local?.Slots.KeyboardOwner == Player;
    private const string NO_KEYBOARD = "Set Device to Keyboard to use the mouse.";
    private const string OTHER_KEYBOARD = "P{0} has the keyboard. Select P{0} to set up the mouse.";
    private const string MOUSE_OFF = "Turn on Mouse controls first.";
    private const string MOUSE_PLAY = "Click the TV during gameplay. F1 opens settings and releases the mouse.";
    internal string MouseHint
    {
        get
        {
            if (OwnsKeyboard) return Map.Mouse.Enabled ? MOUSE_PLAY : MOUSE_OFF;

            var owner = local?.Slots.KeyboardOwner;
            return owner is >= FIRST ? string.Format(OTHER_KEYBOARD, owner + STEP) : NO_KEYBOARD;
        }
    }

    internal const int MOUSE_BUTTON_ROW = 3, MOUSE_ROWS = MOUSE_BUTTON_ROW + MouseProfile.BUTTONS;
    private const int ENABLE_ROW = 0, SPEED_ROW = 1, INVERT_ROW = 2;
    private const string MOUSE_RESET = "Press Reset again to restore mouse settings for this player.";
    private const string F7_BUSY = "F7 is already assigned. Rebind it before enabling mouse controls.";
    internal ControlMap Map => Menu ? launcher : local?[Player] ?? game;
    internal string Title => Menu ? LAUNCHER : selected.Name;
    internal string Status { get; private set; } = string.Empty;
    private ControlId _action => Map.Actions[Row];
    private ControlId _conflict;

    internal PromptStyle Choice(ButtonPrompts prompts) => ShowPlayers ? local!.Choice(Player, prompts) : prompts.Choice;
    internal PromptStyle Style(ButtonPrompts prompts) => ShowPlayers ? local!.Style(Player, prompts) : prompts.Style;

    internal void CycleStyle(ButtonPrompts prompts, Library library)
    {
        var next = (PromptStyle)(((int)Choice(prompts) + STEP) % Enum.GetValues<PromptStyle>().Length);
        try
        {
            if (ShowPlayers) local!.Slots.SetPrompt(Player, next.ToString());
            else
            {
                library.SavePrompts(next);
                prompts.Choice = next;
            }

            Status = string.Empty;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Status = SAVE_ERROR; }
    }

    internal SDL_GamepadButton Press(ControlEvents events, SDL_Event e)
    {
        var button = events.Press(e, stick: true);
        return ControlMap.IsStick(button) && !(Pad && Capturing && Map.Handheld) ? SDL_GAMEPAD_BUTTON_INVALID : button;
    }

    internal void Select(int index, bool pad)
    {
        if (index >= Map.Actions.Length) return;

        Row = index;
        Pad = pad;
        Capturing = true;
        _conflict = ControlId.None;
        Status = Pad
            ? Map.Handheld
                ? HANDHELD
                : BUTTON
            : KEY;
    }

    private void _Save(Library library)
    {
        var path = library.ControlPath(Menu ? null : selected);
        if (ShowPlayers) path = PlayerSlots.ControlPath(path, Player);
        try { Map.Save(path); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Map.Load(path);
            Status = SAVE_ERROR;
        }
    }

    private void _Capture(SDL_Scancode key, SDL_GamepadButton button, Library library)
    {
        if (key == SDL_SCANCODE_F6 || Pad && key == SDL_SCANCODE_ESCAPE || !Pad && button == launcher.DefaultBack)
        {
            Capturing = false;
            Status = string.Empty;
            return;
        }

        if (Pad ? button == SDL_GAMEPAD_BUTTON_INVALID : key == SDL_SCANCODE_UNKNOWN) return;

        if (!Pad && (!ControlMap.Allowed(key) || Map.Mouse.Enabled && key == SDL_SCANCODE_F7))
        {
            Status = RESERVED;
            return;
        }

        if (_NeedsConfirmation(key, button)) return;

        if (Pad) Map.Assign(_action, button);
        else Map.Assign(_action, key);
        Capturing = false;
        Status = string.Empty;
        _Save(library);
    }

    private bool _NeedsConfirmation(SDL_Scancode key, SDL_GamepadButton button)
    {
        var other = Pad ? Map.Controller(button) : Map.Keyboard(key);
        if (other == ControlId.None || other == _action || other == _conflict) return false;

        _conflict = other;
        var swap = Pad ? Map.Pad(_action) != SDL_GAMEPAD_BUTTON_INVALID : Map.Key(_action) != SDL_SCANCODE_UNKNOWN;
        Status = string.Format(swap ? SWAP : REPLACE, Map[other].Name);
        return true;
    }

    private void _PlayerKey(SDL_Scancode key)
    {
        Status = string.Empty;
        if (key is SDL_SCANCODE_A or SDL_SCANCODE_D)
        {
            try { local!.Slots.Cycle(Player, key == SDL_SCANCODE_A ? -STEP : STEP); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Status = SAVE_ERROR; }

            return;
        }

        Player = key == SDL_SCANCODE_C ? (Player + STEP) % PlayerSlots.COUNT : (int)key - (int)SDL_SCANCODE_1;
        Row = FIRST;
    }

    private SDL_Scancode _PadKey(SDL_GamepadButton button) => button switch
    {
        _ when button == launcher.DefaultBack => SDL_SCANCODE_ESCAPE,
        _ when button == launcher.DefaultConfirm => SDL_SCANCODE_RETURN,
        ControlMap.LT => SDL_SCANCODE_PAGEUP,
        ControlMap.RT => SDL_SCANCODE_PAGEDOWN,
        SDL_GAMEPAD_BUTTON_BACK => SDL_SCANCODE_G,
        SDL_GAMEPAD_BUTTON_NORTH => SDL_SCANCODE_TAB,
        SDL_GAMEPAD_BUTTON_WEST => SDL_SCANCODE_R,
        SDL_GAMEPAD_BUTTON_RIGHT_STICK when ShowPlayers => SDL_SCANCODE_C,
        SDL_GAMEPAD_BUTTON_START when ShowPlayers => SDL_SCANCODE_D,
        SDL_GAMEPAD_BUTTON_DPAD_LEFT => SDL_SCANCODE_LEFT,
        SDL_GAMEPAD_BUTTON_DPAD_RIGHT => SDL_SCANCODE_RIGHT,
        SDL_GAMEPAD_BUTTON_DPAD_UP => SDL_SCANCODE_UP,
        SDL_GAMEPAD_BUTTON_DPAD_DOWN => SDL_SCANCODE_DOWN,
        _ => SDL_SCANCODE_UNKNOWN
    };

    private void _Page(int page)
    {
        MouseOpen = ShowPlayers && page == _bindingPages;
        MouseRow = FIRST;
        if (!MouseOpen) Row = page * PageSize;
        Status = string.Empty;
    }

    internal SDL_Scancode MouseClick(int row, bool previous)
    {
        if (row < FIRST || row >= MOUSE_ROWS) return SDL_SCANCODE_UNKNOWN;

        MouseRow = row;
        return previous ? SDL_SCANCODE_LEFT : SDL_SCANCODE_RIGHT;
    }

    private void _MouseInput(SDL_Scancode key, Library library)
    {
        bool reset = Status == MOUSE_RESET;
        Status = string.Empty;
        switch (key)
        {
            case SDL_SCANCODE_F7:
                Status = MouseHint;
                return;
            case SDL_SCANCODE_UP:
            case SDL_SCANCODE_DOWN:
                MouseRow = (MouseRow + MOUSE_ROWS + (key == SDL_SCANCODE_UP ? -STEP : STEP)) % MOUSE_ROWS;
                return;
            case SDL_SCANCODE_R:
                if (!reset) { Status = MOUSE_RESET; return; }

                Map.ResetMouse();
                break;
            case SDL_SCANCODE_LEFT:
            case SDL_SCANCODE_RIGHT:
            case SDL_SCANCODE_RETURN:
                _AdjustMouse(key == SDL_SCANCODE_LEFT ? -STEP : STEP);
                if (Status.Length > FIRST) return;

                break;
            default: return;
        }

        _Save(library);
    }

    private void _AdjustMouse(int delta)
    {
        var mouse = Map.Mouse;
        switch (MouseRow)
        {
            case ENABLE_ROW:
                if (!mouse.Enabled && Map.Keyboard(SDL_SCANCODE_F7) != ControlId.None) Status = F7_BUSY;
                else mouse.Enabled = !mouse.Enabled;
                break;
            case SPEED_ROW: mouse.Adjust(delta); break;
            case INVERT_ROW: mouse.InvertY = !mouse.InvertY; break;
            default: mouse.Cycle(MouseRow - MOUSE_BUTTON_ROW, delta); break;
        }
    }

    internal bool Handle(SDL_Scancode key, SDL_GamepadButton button, Library library)
    {
        if (Capturing)
        {
            _Capture(key, button, library);
            return false;
        }

        return _HandleKey(button == SDL_GAMEPAD_BUTTON_INVALID ? key : _PadKey(button), library);
    }

    private bool _HandleKey(SDL_Scancode key, Library library)
    {
        if (key == SDL_SCANCODE_UNKNOWN) return false;

        if (_HandleGuide(key)) return false;

        if ((ShowPlayers && key == SDL_SCANCODE_M) || (MouseOpen && key == SDL_SCANCODE_ESCAPE))
        {
            _Page(MouseOpen ? Row / PageSize : _bindingPages);
            return false;
        }

        if (key is SDL_SCANCODE_ESCAPE or SDL_SCANCODE_F6) return true;

        if (ShowPlayers && key is SDL_SCANCODE_C or SDL_SCANCODE_A or SDL_SCANCODE_D or >= SDL_SCANCODE_1 and <= SDL_SCANCODE_4)
        {
            _PlayerKey(key);
            return false;
        }

        _Navigate(key, library);
        return false;
    }

    private bool _HandleGuide(SDL_Scancode key)
    {
        if (!GuideOpen && (!CanShowGuide || key != SDL_SCANCODE_G)) return false;

        if (key is SDL_SCANCODE_G or SDL_SCANCODE_ESCAPE or SDL_SCANCODE_RETURN or SDL_SCANCODE_F6)
        {
            GuideOpen = !GuideOpen;
            Status = string.Empty;
        }

        return true;
    }

    private void _Navigate(SDL_Scancode key, Library library)
    {
        if (MouseOpen && key is not (SDL_SCANCODE_TAB or SDL_SCANCODE_PAGEUP or SDL_SCANCODE_PAGEDOWN))
        {
            _MouseInput(key, library);
            return;
        }

        bool reset = Status == RESET;
        Status = string.Empty;
        switch (key)
        {
            case SDL_SCANCODE_TAB:
                Menu = !Menu;
                _Page(FIRST);
                break;
            case SDL_SCANCODE_LEFT:
            case SDL_SCANCODE_RIGHT:
                Pad = !Pad;
                break;
            case SDL_SCANCODE_UP:
            case SDL_SCANCODE_DOWN:
                var count = Map.Actions.Length;
                Row = (Row + count + (key == SDL_SCANCODE_UP ? -STEP : STEP)) % count;
                break;
            case SDL_SCANCODE_PAGEUP:
            case SDL_SCANCODE_PAGEDOWN:
                _Page((Page + PageCount + (key == SDL_SCANCODE_PAGEUP ? -STEP : STEP)) % PageCount);
                break;
            case SDL_SCANCODE_RETURN:
                Select(Row, Pad);
                break;
            case SDL_SCANCODE_R:
                if (!reset) { Status = RESET; break; }

                Map.Reset();
                _Save(library);
                break;
        }
    }
}
