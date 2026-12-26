using SDL;
using static SDL.SDL_Scancode;
using static SDL.SDL_GamepadButton;

namespace Boom.Launcher;

internal sealed class ControlEditor(ControlMap launcher, ControlMap game, Game selected)
{
    internal static readonly ControlMap Navigation = ControlMap.Launcher();
    internal const int PAGE_SIZE = 12;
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
    internal int Page => Row / PAGE_SIZE;
    internal int PageCount => (Map.Actions.Length + PAGE_SIZE - STEP) / PAGE_SIZE;
    internal ControlMap Map => Menu ? launcher : game;
    internal string Title => Menu ? LAUNCHER : selected.Name;
    internal string Status { get; private set; } = string.Empty;
    private ControlId _action => Map.Actions[Row];
    private ControlId _conflict;

    internal void CycleStyle(ButtonPrompts prompts, Library library)
    {
        var next = (PromptStyle)(((int)prompts.Choice + STEP) % Enum.GetValues<PromptStyle>().Length);
        try
        {
            library.SavePrompts(next);
            prompts.Choice = next;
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
            SDL_GAMEPAD_BUTTON_DPAD_LEFT => SDL_SCANCODE_LEFT,
            SDL_GAMEPAD_BUTTON_DPAD_RIGHT => SDL_SCANCODE_RIGHT,
            SDL_GAMEPAD_BUTTON_DPAD_UP => SDL_SCANCODE_UP,
            SDL_GAMEPAD_BUTTON_DPAD_DOWN => SDL_SCANCODE_DOWN,
            _ => SDL_SCANCODE_UNKNOWN
        };

        if (key == SDL_SCANCODE_UNKNOWN) return false;

        if (key is SDL_SCANCODE_ESCAPE or SDL_SCANCODE_F6) return true;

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
                Row = (Page + PageCount + (key == SDL_SCANCODE_PAGEUP ? -STEP : STEP)) % PageCount * PAGE_SIZE;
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
