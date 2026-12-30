using static SDL.SDL_GamepadButton;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private const int CAPTION_MID = CAMERA_TAB_Y + CAMERA_TAB_H / HALVES;
    private const int CAPTION_PAD = 16, CAPTION_GAP = 10, CAPTION_KEY = 44;
    private const float CAPTION_SCALE = .82f;
    private const string MOVE_HINT = "Move", LOOK_HINT = "Look", DRAG_HINT = "Drag to look", HEIGHT_HINT = "Height";
    private const string FOV_HINT = "FOV", SELECT_HINT = "Select", ADJUST_HINT = "Adjust", PAN_HINT = "Drag to pan";
    private const string PHOTO_SPACE = "Space", PHOTO_CTRL = "Ctrl";

    private void _PhotoHeader(bool controller)
    {
        const int titleWidth = 236, iconX = PHOTO_LEFT + 30, textLeft = iconX + 28;
        const int textWidth = PHOTO_LEFT + titleWidth - textLeft - CAPTION_PAD;
        _Box(PHOTO_LEFT, CAMERA_TAB_Y, titleWidth, CAMERA_TAB_H, INK, PHOTO_ALPHA);
        _CameraIcon(iconX, CAPTION_MID, LYRIC_COLOR);
        _PhotoHeading(textLeft + textWidth / HALVES, CAPTION_MID - PHOTO_LARGE / HALVES, PHOTO_LARGE,
            PHOTO_TITLE, WHITE, textWidth, Face.BlackItalic);
        if (!_freeCamera) return;

        _Box(CAMERA_TAB_X, CAMERA_TAB_Y, CAMERA_TAB_W, CAMERA_TAB_H, INK, PHOTO_ALPHA);
        const int previous = CAMERA_TAB_X + CAPTION_PAD + CAPTION_KEY / HALVES, next = previous + CAPTION_KEY;
        const int labelLeft = next + CAPTION_KEY / HALVES + CAPTION_GAP;
        const int labelWidth = PHOTO_RIGHT - CAPTION_PAD - labelLeft;
        _Keycap(previous, CAPTION_MID, _KeyLabel(controller, ControlId.Previous), WHITE, INK, CAPTION_SCALE, CAPTION_KEY);
        _Keycap(next, CAPTION_MID, _KeyLabel(controller, ControlId.Next), WHITE, INK, CAPTION_SCALE, CAPTION_KEY);
        _PhotoHeading(labelLeft + labelWidth / HALVES, CAPTION_MID - PHOTO_NORMAL / HALVES, PHOTO_NORMAL,
            _cameraPage ? EDIT_PHOTO : FREE_CAMERA, PAPER, labelWidth, Face.ExtraBold);
        _FlightHint(controller);
    }

    private void _FlightHint(bool controller)
    {
        const int keyGap = 5, dividerHeight = 20, dividerAlpha = 92, padding = 14;
        const int textY = CAPTION_MID - 11, guideWidth = 706;
        const string wasd = "WASD";
        var x = (WIDTH - guideWidth) / HALVES;
        float Key(string name, float left)
        {
            if (name.Length == SINGLE_CHAR)
            {
                const int square = 25, top = CAPTION_MID - square / HALVES, text = 15, baseline = CAPTION_MID - 10;
                _Plate(left, top, square, square, LYRIC_COLOR, LYRIC_COLOR, radius: CORNER_RADIUS);
                _Text(left + square / HALVES, baseline, text, name, INK, square, Face.ExtraBold);
                return left + square;
            }

            var width = Math.Max(KEYCAP_MIN_WIDTH, PADDING + CHAR_WIDTH * name.Length);
            return _Keycap(left + width * CAPTION_SCALE / HALVES, CAPTION_MID, name, LYRIC_COLOR, INK, CAPTION_SCALE);
        }

        void Divider(int offset) => _Box(x + offset, CAPTION_MID - dividerHeight / HALVES, STEP, dividerHeight, WHITE, dividerAlpha);
        void Label(float left, string text, int limit) => _Text(left + CAPTION_GAP, textY, PHOTO_NORMAL, text, WHITE, limit, Face.ExtraBold, true);

        if (controller)
        {
            const int padWidth = 464, look = 138, height = 268, padLabel = 80;
            x = (WIDTH - padWidth) / HALVES;
            _Box(x, CAMERA_TAB_Y, padWidth, CAMERA_TAB_H, INK, PHOTO_ALPHA);
            Label(Key(Prompts.Label(SDL_GAMEPAD_BUTTON_LEFT_STICK), x + padding), MOVE_HINT, padLabel);
            Divider(look - padding);
            Label(Key(Prompts.Label(SDL_GAMEPAD_BUTTON_RIGHT_STICK), x + look), LOOK_HINT, padLabel);
            Divider(height - padding);
            var trigger = Key(Prompts.Label(ControlMap.RT), x + height);
            Label(Key(Prompts.Label(ControlMap.LT), trigger + keyGap), HEIGHT_HINT, padLabel);
            return;
        }

        const int drag = 223, lift = 399, wheel = 614, mouseGap = 11, labelLimit = 78, dragLimit = 120;
        const int toolsWidth = 384;
        if (!_cameraPage) x = (WIDTH - toolsWidth) / HALVES;
        _Box(x, CAMERA_TAB_Y, _cameraPage ? guideWidth : toolsWidth, CAMERA_TAB_H, INK, PHOTO_ALPHA);
        var right = wasd.Aggregate((float)x + padding, (left, letter) => Key(letter.ToString(), left) + keyGap);
        Label(right - keyGap, MOVE_HINT, labelLimit);
        Divider(drag - padding);
        _PhotoMouse(x + drag + mouseGap, false);
        var pan = !_cameraPage && _studio?.Edits.Zoom > PhotoEdits.MIN_ZOOM;
        Label(x + drag + mouseGap * HALVES, pan ? PAN_HINT : DRAG_HINT, dragLimit);
        if (!_cameraPage) return;

        Divider(lift - padding);
        var space = Key(PHOTO_SPACE, x + lift);
        Label(Key(PHOTO_CTRL, space + keyGap), HEIGHT_HINT, labelLimit);
        Divider(wheel - padding);
        _PhotoMouse(x + wheel + mouseGap, true);
        Label(x + wheel + mouseGap * HALVES, FOV_HINT, labelLimit);
    }

    private void _PhotoMouse(float x, bool wheel)
    {
        const int y = CAPTION_MID, half = 10, rise = 14, border = 2, radius = 9, button = 7;
        const int scroll = 3, scrollHeight = 9;
        _Plate(x - half, y - rise, half * HALVES, rise * HALVES, WHITE, WHITE, radius: radius);
        _Plate(x - half + border, y - rise + border, (half - border) * HALVES, (rise - border) * HALVES,
            INK, INK, radius: radius - border);
        if (wheel)
            _Plate(x - scroll, y - rise + border * HALVES, scroll * HALVES, scrollHeight, LYRIC_COLOR, LYRIC_COLOR, radius: scroll);
        else
            _Plate(x - half + border, y - rise + border, button, rise - border, LYRIC_COLOR, LYRIC_COLOR, radius: border);
    }

    private void _PhotoNavigation(bool controller)
    {
        const int y = PHOTO_FOOT - 12, limit = 100, adjust = PHOTO_LEFT + 187, pair = 60;
        const int inset = 18, arrowSize = 5, arrowWidth = 3, spacing = 30, radius = 4, half = 13;
        if (controller)
        {
            const string both = SELECT_HINT + PAIR_SEPARATOR + ADJUST_HINT;
            const int arm = 5, center = PHOTO_LEFT + half, tip = center + half;
            _Box(center - arm, PHOTO_FOOT - half, arm * HALVES, half * HALVES, WHITE);
            _Box(PHOTO_LEFT, PHOTO_FOOT - arm, half * HALVES, arm * HALVES, WHITE);
            _Text(tip + CAPTION_GAP, y, PHOTO_NORMAL, both, WHITE, limit * HALVES, Face.ExtraBold, true);
            return;
        }

        void Pair(int left, bool vertical, string label)
        {
            Array.ForEach(CORNERS, sign =>
            {
                var x = left + inset + (sign > ORIGIN ? spacing : ORIGIN);
                _Plate(x - half, PHOTO_FOOT - half, half * HALVES, half * HALVES, WHITE, WHITE, radius: radius);
                var tip = (arrowSize - STEP) * sign;
                Array.ForEach(CORNERS, side =>
                {
                    var wing = side * arrowSize;
                    if (vertical) _Stroke(x, PHOTO_FOOT + tip, x + wing, PHOTO_FOOT - tip, arrowWidth, INK);
                    else _Stroke(x + tip, PHOTO_FOOT, x - tip, PHOTO_FOOT + wing, arrowWidth, INK);
                });
            });
            _Text(left + pair + CAPTION_GAP, y, PHOTO_NORMAL, label, WHITE, limit, Face.ExtraBold, true);
        }

        Pair(PHOTO_LEFT, false, SELECT_HINT);
        Pair(adjust, true, ADJUST_HINT);
    }
}
