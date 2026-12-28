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
        _maps = Enumerable.Range(0, PlayerSlots.Count).Select(player =>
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
    internal static readonly ControlMap Navigation = ControlMap.Launcher();
    private const int PAGE_SIZE = 12, PLAYER_PAGE_SIZE = 11;
    private const int STEP = 1, FIRST = 0;
    private const string LAUNCHER = "Launcher";
    private const string SWAP = "Press again to swap with {0}.   F6 to cancel";
    private const string REPLACE = "Press again to remove this binding from {0}.   F6 to cancel";
    private const string RESET = "Press Reset again to restore this profile.";
    private const string KEY = "Press a key.   F6 to cancel", BUTTON = "Press a controller button or trigger.   F6 to cancel";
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
    internal int Page => Row / PageSize;
    internal int PageCount => (Map.Actions.Length + PageSize - STEP) / PageSize;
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

    internal void Select(int index, bool pad)
    {
        if (index >= Map.Actions.Length) return;

        Row = index;
        Pad = pad;
        Capturing = true;
        _conflict = ControlId.None;
        Status = Pad ? BUTTON : KEY;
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

        if (!Pad && !ControlMap.Allowed(key))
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

        Player = key == SDL_SCANCODE_C ? (Player + STEP) % PlayerSlots.Count : (int)key - (int)SDL_SCANCODE_1;
        Row = FIRST;
    }

    internal bool Handle(SDL_Scancode key, SDL_GamepadButton button, Library library)
    {
        if (Capturing)
        {
            _Capture(key, button, library);
            return false;
        }

        if (button != SDL_GAMEPAD_BUTTON_INVALID) key = button switch
        {
            _ when button == launcher.DefaultBack => SDL_SCANCODE_ESCAPE,
            _ when button == launcher.DefaultConfirm => SDL_SCANCODE_RETURN,
            ControlMap.LT => SDL_SCANCODE_PAGEUP,
            ControlMap.RT => SDL_SCANCODE_PAGEDOWN,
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

        if (key == SDL_SCANCODE_UNKNOWN) return false;

        if (key is SDL_SCANCODE_ESCAPE or SDL_SCANCODE_F6) return true;

        if (ShowPlayers && key is SDL_SCANCODE_C or SDL_SCANCODE_A or SDL_SCANCODE_D or >= SDL_SCANCODE_1 and <= SDL_SCANCODE_4)
        {
            _PlayerKey(key);
            return false;
        }

        bool reset = Status == RESET;
        Status = string.Empty;
        switch (key)
        {
            case SDL_SCANCODE_TAB:
                Menu = !Menu;
                Row = FIRST;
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
                Row = (Page + PageCount + (key == SDL_SCANCODE_PAGEUP ? -STEP : STEP)) % PageCount * PageSize;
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

        return false;
    }
}
