using static SDL.SDL_GamepadButton;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    internal ButtonPrompts Prompts { get; } = new();

    private bool _Symbol(float x, float y, string label, uint color)
    {
        const int size = 8, stroke = 3, diameter = size * 2;
        if (Prompts.Style != PromptStyle.PlayStation) return false;

        switch (label)
        {
            case "Cross":
                _Stroke(x-size, y-size, x+size, y+size, stroke, color);
                _Stroke(x-size, y+size, x+size, y-size, stroke, color);
                break;
            case "Circle":
                const int segments = 20;
                float px = x + size, py = y;
                Array.ForEach(Enumerable.Range(STEP, segments).ToArray(), i =>
                {
                    var (s, c) = MathF.SinCos(MathF.Tau * i / segments);
                    float nextX = x + c * size, nextY = y + s * size;
                    _Stroke(px, py, nextX, nextY, stroke, color);
                    px = nextX;
                    py = nextY;
                });
                break;
            case "Square":
                _Outline(x-size, y-size, diameter, diameter, stroke, color);
                break;
            case "Triangle":
                _Stroke(x, y-size, x+size, y+size, stroke, color);
                _Stroke(x+size, y+size, x-size, y+size, stroke, color);
                _Stroke(x-size, y+size, x, y-size, stroke, color);
                break;
            default: return false;
        }

        return true;
    }

    private string[] _PadCommands() =>
    [
        Prompts.Label(SDL_GAMEPAD_BUTTON_NORTH) + "   Profile",
        Prompts.Label(SDL_GAMEPAD_BUTTON_LEFT_SHOULDER) + "   Previous",
        Prompts.Label(SDL_GAMEPAD_BUTTON_RIGHT_SHOULDER) + "   Next",
        Prompts.Label(SDL_GAMEPAD_BUTTON_WEST) + "   Reset",
        Prompts.Label(SDL_GAMEPAD_BUTTON_SOUTH) + "   Back"
    ];

    private string _GameShortcut(bool controller, ControlId id) =>
        controller && GameControls.Pad(id) != SDL_GAMEPAD_BUTTON_INVALID ? _GameLabel(id) : KeyName(GameControls.Key(id));

    private void _PadGuide(int selected)
    {
        const int offset = 15;
        const string title = "BUTTONS", other = "SHOULDERS & MENU";
        _Text(KEYBOARD_X, HEADING_Y, HEADING_SIZE, title, _Accent(selected), GUIDE_HEIGHT, Face.BlackItalic);
        _Text(DISPLAY_X, HEADING_Y, HEADING_SIZE, other, _Accent(selected), GUIDE_HEIGHT, Face.BlackItalic);
        _Box(CONTROLS_RULE_LEFT, CONTROLS_RULE_TOP, RULE_THICKNESS, CONTROLS_RULE_LENGTH, QUIET, RULE_OPACITY);

        void Line(int x, int row, ControlId id)
        {
            int y = LINE_TOP + row * LINE_STEP;
            _Keycap(x - KEY_OFFSET, y, _GameLabel(id));
            _Text(x + offset, y - LABEL_RISE, LABEL_SIZE, GameControls[id].Name, WHITE, CONTROLS_LABEL_LIMIT);
        }

        Line(KEY_COLUMN, MOVEMENT_ROW, ControlId.A);
        Line(KEY_COLUMN, RULE_THICKNESS, ControlId.B);
        Line(KEY_COLUMN, SHOULDER_ROW, ControlId.X);
        Line(KEY_COLUMN, START_ROW, ControlId.Y);
        Line(KEY_COLUMN, LAST_ROW, ControlId.Start);
        Line(DISPLAY_COLUMN, MOVEMENT_ROW, ControlId.L);
        Line(DISPLAY_COLUMN, RULE_THICKNESS, ControlId.R);
        Line(DISPLAY_COLUMN, SHOULDER_ROW, ControlId.ZL);
        Line(DISPLAY_COLUMN, START_ROW, ControlId.ZR);
        Line(DISPLAY_COLUMN, LAST_ROW, ControlId.Select);
    }

    private string _GameLabel(ControlId id) =>
        Prompts.Label(GameControls.Pad(id));
}
