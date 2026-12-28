using SDL;
using static SDL.SDL_Scancode;

namespace Boom.Launcher;

internal enum SingleChoice { Pending, Yes, No, Remember }

internal sealed unsafe partial class Picker
{
    private const string COOP_LAYOUT = "Screen Layout (2P)", SINGLE_TITLE = "Switch to Single Screen?";
    private const string SINGLE_WARNING = "The second player’s view may no longer be visible in Single Screen mode.";
    private const string SINGLE_HINT = "Save this choice to keep Single Screen the next time Player 2 joins.";
    private const string SINGLE_YES = "Yes", SINGLE_NO = "No", SINGLE_REMEMBER = "Yes, Remember My Choice";
    private const int SHORT_CHOICE_WIDTH = 140, SINGLE_GAP = 20, REMEMBER_WIDTH = 320;
    private const int SINGLE_LEFT = (WIDTH - (SHORT_CHOICE_WIDTH + SINGLE_GAP) * HALVES - REMEMBER_WIDTH) / HALVES;
    private static readonly (SingleChoice Choice, string Text, int X, int Width)[] SINGLE_BUTTONS =
    [
        (SingleChoice.Yes, SINGLE_YES, SINGLE_LEFT, SHORT_CHOICE_WIDTH),
        (SingleChoice.No, SINGLE_NO, SINGLE_LEFT + SHORT_CHOICE_WIDTH + SINGLE_GAP, SHORT_CHOICE_WIDTH),
        (SingleChoice.Remember, SINGLE_REMEMBER, WIDTH - SINGLE_LEFT - REMEMBER_WIDTH, REMEMBER_WIDTH)
    ];
    private int _singleFocus;
    internal bool Coop { get; set; }
    internal bool ConfirmSingle { get; set; }

    internal void AskSingle()
    {
        _singleFocus = Array.FindIndex(SINGLE_BUTTONS, button => button.Choice == SingleChoice.No);
        ConfirmSingle = true;
    }

    internal SingleChoice ConfirmInput(SDL_Scancode key, SDL_GamepadButton button, float x, float y)
    {
        if (!ConfirmSingle) return SingleChoice.Pending;

        var input = key == SDL_SCANCODE_UNKNOWN ? MenuControls.Controller(button) : MenuControls.Keyboard(key);
        var choice = key == SDL_SCANCODE_AC_BACK ? SingleChoice.No : ControlMap.Navigation(input) switch
        {
            SDL_SCANCODE_ESCAPE => SingleChoice.No,
            SDL_SCANCODE_RETURN => SINGLE_BUTTONS[_singleFocus].Choice,
            SDL_SCANCODE_LEFT or SDL_SCANCODE_UP => _MoveSingle(-STEP),
            SDL_SCANCODE_RIGHT or SDL_SCANCODE_DOWN => _MoveSingle(STEP),
            _ => _SingleAt(x, y)
        };
        if (choice != SingleChoice.Pending) ConfirmSingle = false;
        return choice;
    }

    private SingleChoice _MoveSingle(int delta)
    {
        _singleFocus = _Wrap(_singleFocus, delta, SINGLE_BUTTONS.Length);
        return SingleChoice.Pending;
    }

    private static SingleChoice _SingleAt(float x, float y)
    {
        if (y < UPDATE_Y || y >= UPDATE_Y + IMPORT_HEIGHT) return SingleChoice.Pending;

        return Array.Find(SINGLE_BUTTONS, button => x >= button.X && x < button.X + button.Width).Choice;
    }

    private void _DrawSingle()
    {
        _DialogPanel(SINGLE_TITLE, SINGLE_WARNING, SINGLE_HINT);
        Array.ForEach(SINGLE_BUTTONS, button =>
            _DialogButton(button.X, button.Text, button.Choice == SINGLE_BUTTONS[_singleFocus].Choice, button.Width));
    }
}
