using static SDL.SDL_GamepadButton;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    internal ButtonPrompts Prompts { get; } = new();

    private const int SEGMENTS = 20;
    private static readonly (float Sin, float Cos)[] CIRCLE = Enumerable.Range(STEP, SEGMENTS)
        .Select(i => MathF.SinCos(MathF.Tau * i / SEGMENTS)).ToArray();

    private void _Symbol(float x, float y, string label, uint color, float scale)
    {
        const int extent = 8, thickness = 3;
        float size = extent * scale, stroke = thickness * scale, diameter = size * HALVES;

        switch (label)
        {
            case ButtonPrompts.CROSS:
                _Stroke(x-size, y-size, x+size, y+size, stroke, color);
                _Stroke(x-size, y+size, x+size, y-size, stroke, color);
                break;
            case ButtonPrompts.CIRCLE:
                float px = x + size, py = y;
                Array.ForEach(CIRCLE, point =>
                {
                    var (s, c) = point;
                    float nextX = x + c * size, nextY = y + s * size;
                    _Stroke(px, py, nextX, nextY, stroke, color);
                    px = nextX;
                    py = nextY;
                });
                break;
            case ButtonPrompts.SQUARE:
                _Outline(x-size, y-size, diameter, diameter, stroke, color);
                break;
            case ButtonPrompts.TRIANGLE:
                _Stroke(x, y-size, x+size, y+size, stroke, color);
                _Stroke(x+size, y+size, x-size, y+size, stroke, color);
                _Stroke(x-size, y+size, x, y-size, stroke, color);
                break;
        }
    }

    private (ControlMap Map, PromptStyle Style) _ControllerGuide()
    {
        if (Editor is { GuideOpen: true } guide) return (guide.Map, guide.Style(Prompts));

        if (_currentLocal is not { } local) return (GameControls, Prompts.Style);

        int player = local.Slots.PlayerFor(Prompts.Active);
        return (local[player], local.Style(player, Prompts));
    }

    private void _GameShortcut(int x, bool controller, ControlId id)
    {
        var (map, style) = _ControllerGuide();
        var pad = map.Pad(id);
        var key = controller && pad != SDL_GAMEPAD_BUTTON_INVALID ? ButtonPrompts.Label(pad, style) : KeyName(GameControls.Key(id));
        _Keycap(x, KEY_TOP, key, style: style);
    }

    private void _PadGuide(int selected)
    {
        const int offset = 15;
        const string title = "BUTTONS", other = "SHOULDERS & MENU";
        _Text(KEYBOARD_X, HEADING_Y, HEADING_SIZE, title, _Accent(selected), GUIDE_HEIGHT, Face.BlackItalic);
        _Text(DISPLAY_X, HEADING_Y, HEADING_SIZE, other, _Accent(selected), GUIDE_HEIGHT, Face.BlackItalic);
        _Box(CONTROLS_RULE_LEFT, CONTROLS_RULE_TOP, RULE_THICKNESS, CONTROLS_RULE_LENGTH, QUIET, RULE_OPACITY);

        var (map, style) = _ControllerGuide();
        void Line(int x, int row, ControlId id)
        {
            int y = LINE_TOP + row * LINE_STEP;
            _Keycap(x - KEY_OFFSET, y, ButtonPrompts.Label(map.Pad(id), style), style: style);
            _Text(x + offset, y - LABEL_RISE, LABEL_SIZE, map[id].Name, WHITE, CONTROLS_LABEL_LIMIT);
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

    private void _Controls(int selected, bool controller)
    {
        bool tv = Game.All[selected].WiiU;
        _Plate(GUIDE_X, GUIDE_Y, GUIDE_WIDTH, GUIDE_HEIGHT, INK, INK, -GUIDE_LEAN, opacity: GUIDE_ALPHA);
        if (controller)
        {
            _PadGuide(selected);
            return;
        }

        _Text(KEYBOARD_X, HEADING_Y, HEADING_SIZE, KEYBOARD_HEADING, _Accent(selected), GUIDE_HEIGHT, Face.BlackItalic);
        _Text(DISPLAY_X, HEADING_Y, HEADING_SIZE, DISPLAY_HEADING, _Accent(selected), GUIDE_HEIGHT, Face.BlackItalic);
        _Box(CONTROLS_RULE_LEFT, CONTROLS_RULE_TOP, RULE_THICKNESS, CONTROLS_RULE_LENGTH, QUIET, RULE_OPACITY);
        void Line(int x, int row, string key, string label)
        {
            int y = LINE_TOP+row*LINE_STEP;
            _Keycap(x-KEY_OFFSET, y, key);
            _Text(x+LABEL_OFFSET, y-LABEL_RISE, LABEL_SIZE, label, WHITE, CONTROLS_LABEL_LIMIT);
        }

        Line(KEY_COLUMN, MOVEMENT_ROW, _Movement(tv), MOVE_LABEL);
        Line(KEY_COLUMN, RULE_THICKNESS, _KeyPair(ControlId.A, ControlId.B), ACTIONS_LABEL);
        Line(KEY_COLUMN, SHOULDER_ROW, _KeyPair(ControlId.L, ControlId.R), SHOULDERS_LABEL);
        Line(KEY_COLUMN, START_ROW, _KeyPair(ControlId.AltStart, ControlId.Start), tv ? PLUS_LABEL : START_LABEL);
        Line(KEY_COLUMN, LAST_ROW, KeyName(GameControls.Key(ControlId.Select)), tv ? MINUS_ACTION : SELECT_ACTION);
        Line(DISPLAY_COLUMN, MOVEMENT_ROW, OVERLAY_KEYS, OVERLAY_LABEL);
        Line(DISPLAY_COLUMN, RULE_THICKNESS, KeyName(GameControls.Key(ControlId.Expand)), tv ? TOGGLE_PAD : TOGGLE_TOUCH);
        Line(DISPLAY_COLUMN, SHOULDER_ROW, KeyName(GameControls.Key(ControlId.Cycle)), CYCLE_HELP);
        Line(DISPLAY_COLUMN, START_ROW, MOUSE_LABEL, TOUCH_HELP);
        Line(DISPLAY_COLUMN, LAST_ROW, CLOSE_KEYS, CLOSE_LABEL);
    }
}
