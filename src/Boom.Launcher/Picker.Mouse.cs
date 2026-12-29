namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private const int MOUSE_TAB = 374;
    private static readonly string[] MOUSE_ROWS =
    [
        "Mouse controls", "Camera sensitivity", "Invert vertical look",
        "Left button", "Middle button", "Right button", "Side button 1", "Side button 2"
    ];

    private void _MouseTab(ControlEditor editor, int top, uint accent)
    {
        const string key = "M", mouse = "Mouse", bindings = "Bindings";
        const int keyX = 32, labelX = 116, labelWidth = 120, inset = 6, size = 18;
        const byte alpha = 22;
        _Box(MOUSE_TAB, top, KEY_LEFT - MOUSE_TAB, BIND_ROW - ROW_GAP, WHITE, alpha);
        _Keycap(MOUSE_TAB + keyX, top + CELL_CENTER, key, accent, scale: BIND_SCALE);
        _Text(MOUSE_TAB + labelX, top + inset, size, editor.MouseOpen ? bindings : mouse, accent, labelWidth, Face.ExtraBold);
    }

    private static string _MouseValue(ControlEditor editor, int row)
    {
        const string on = "On", off = "Off", inactive = "On (inactive)", disabled = "Unbound", attack = "Y   /   Attack", scale = "{0} / {1}";
        const int enabled = 0, speed = 1, inverted = 2;
        var map = editor.Map;
        var mouse = map.Mouse;
        if (row == enabled && mouse.Enabled && !editor.OwnsKeyboard) return inactive;

        if (row == enabled) return mouse.Enabled ? on : off;

        if (row == speed) return string.Format(scale, mouse.Sensitivity, MouseProfile.MAX);

        if (row == inverted) return mouse.InvertY ? on : off;

        var id = mouse.Action((byte)(row - ControlEditor.MOUSE_BUTTON_ROW + STEP));
        return id switch { ControlId.None => disabled, ControlId.Y => attack, _ => map[id].Name };
    }

    private void _MousePage(ControlEditor editor, int top, uint accent)
    {
        const string title = "MOUSE", heading = "RISE OF LYRIC", capture = "F7";
        const string instructions = "Toggle capture or click the TV to start. F1 opens settings.";
        const string captureTip = "Click the TV to aim. F1 opens settings and releases the cursor.";
        const int inset = 19, padding = 6, size = 18, labelWidth = 350, valueWidth = 418;
        const int hint = 522, keyX = 323, textX = 380, textWidth = 688;
        const byte idle = 13, selected = 43;
        _Text(GRID_LEFT + inset, top + padding, size, title, QUIET, labelWidth, Face.ExtraBold, true);
        _Text(PAD_LEFT, top + padding, size, heading, QUIET, valueWidth, Face.ExtraBold);
        Array.ForEach(Enumerable.Range(ORIGIN, MOUSE_ROWS.Length).ToArray(), row =>
        {
            var active = row == editor.MouseRow;
            var y = top + (row + STEP) * BIND_ROW;
            _Box(GRID_LEFT, y, GRID_RIGHT - GRID_LEFT, BIND_ROW - ROW_GAP, WHITE, active ? selected : idle);
            _Text(GRID_LEFT + inset, y + padding, size, MOUSE_ROWS[row], active ? accent : WHITE, labelWidth, Face.ExtraBold, true);
            if (active) _Box(KEY_LEFT, y, GRID_RIGHT - KEY_LEFT, BIND_ROW - ROW_GAP, accent);
            var text = active ? INK : WHITE;
            _Chevron(KEY_LEFT + inset, y + CELL_CENTER, -ADVANCE, text);
            _Chevron(GRID_RIGHT - inset, y + CELL_CENTER, ADVANCE, text);
            _Text(PAD_LEFT, y + padding, size, _MouseValue(editor, row), text, valueWidth, Face.ExtraBold);
        });
        bool showingHint = editor.Status == editor.MouseHint;
        if (!editor.OwnsKeyboard && !showingHint)
        {
            _Text(CENTER_X, hint, size, editor.MouseHint, accent, textWidth, Face.ExtraBold);
            return;
        }

        _Keycap(keyX, hint + CELL_CENTER, capture, accent, scale: BIND_SCALE);
        _Text(textX, hint + padding, size, showingHint && editor.OwnsKeyboard && editor.Map.Mouse.Enabled ? captureTip : instructions,
            WHITE, textWidth, Face.ExtraBold, true);
    }
}
