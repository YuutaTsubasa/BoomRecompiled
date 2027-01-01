namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private const uint INK = 0x141a1b, PAPER = 0xfff2cf, QUIET = 0xc2c3b8;
    private static uint _Accent(int selected) => selected switch
    {
        0 => LYRIC_COLOR, CRYSTAL_INDEX => CRYSTAL_COLOR, _ => ICE_COLOR
    };
    private void _Chevron(float x, float y, int direction, uint color)
    {
        _Stroke(x - direction * TAIL_OFFSET, y - ARROW_HALF, x + direction * TIP_OFFSET, y, ARROW_STROKE, color);
        _Stroke(x + direction * TIP_OFFSET, y, x - direction * TAIL_OFFSET, y + ARROW_HALF, ARROW_STROKE, color);
    }

    private void _Outline(float x, float y, float w, float h, float line, uint c)
    {
        _Box(x + 1, y, w - EDGE_PADDING, line, c);
        _Box(x + 1, y + h - line, w - EDGE_PADDING, line, c);
        _Box(x, y + 1, line, h - EDGE_PADDING, c);
        _Box(x + w - line, y + 1, line, h - EDGE_PADDING, c);
    }

    private void _Monitor(float x, float y, uint color, float s = NATURAL_SCALE)
    {
        _Outline(x - MONITOR_HALF*s, y - MONITOR_RISE*s, MONITOR_WIDTH*s, MONITOR_HEIGHT*s, STAND_STROKE*s, color);
        _Box(x - STEM_HALF*s, y + STEM_TOP*s, STEM_WIDTH*s, STEM_HEIGHT*s, color);
        _Box(x - STEM_TOP*s, y + MONITOR_RISE*s, MONITOR_HALF*s, STAND_STROKE*s, color);
    }

    private void _RowIcon(MenuAction kind, float x, float y, uint color)
    {
        if (kind is MenuAction.Layout or MenuAction.MainDisplay or MenuAction.TouchDisplay) _Monitor(x, y, color, MONITOR_SCALE);
        else if (kind == MenuAction.Photo) _CameraIcon(x, y, color);
        else if (kind == MenuAction.Advanced)
        {
            const int half = 13, inset = 5, rise = 6, size = 7, weight = 2;
            Array.ForEach(CORNERS, side =>
            {
                float line = y + side * rise;
                _Stroke(x - half, line, x + half, line, weight, color);
                _Box(x - side * inset - size / HALVES, line - size / HALVES, size, size, color);
            });
        }
        else if (kind == MenuAction.Swap)
        {
            const int offset = 6, half = 11, weight = 3;
            _Stroke(x-half, y-offset, x+half, y-offset, weight, color);
            _Chevron(x+half, y-offset, ADVANCE, color);
            _Stroke(x-half, y+offset, x+half, y+offset, weight, color);
            _Chevron(x-half, y+offset, -ADVANCE, color);
        }
        else if (kind == MenuAction.Interpolation)
        {
            const int offset = 7;
            _Chevron(x-offset, y, ADVANCE, color);
            _Chevron(x+offset, y, ADVANCE, color);
        }
        else if (kind == MenuAction.Renderer)
        {
            _Outline(x-SCREEN_HALF, y-SCREEN_RISE, SCREEN_WIDTH, SCREEN_HEIGHT, OUTLINE_STROKE, color);
            const int chipHalf = 7, chipSize = 14;
            _Box(x-chipHalf, y-chipHalf, chipSize, chipSize, color);
        }
        else if (kind is MenuAction.Scale or MenuAction.TvScale or MenuAction.ShadowScale or MenuAction.WindowMode or MenuAction.Aspect)
        {
            _Outline(x-SCREEN_HALF, y-SCREEN_RISE, SCREEN_WIDTH, SCREEN_HEIGHT, OUTLINE_STROKE, color);
            Array.ForEach(CORNERS, i => Array.ForEach(CORNERS, j =>
                _Triangle(color, x+ARROW_X*i, y+ROW_ICON_ARROW_Y*j, x+ARROW_TAIL*i, y+ROW_ICON_ARROW_Y*j, x+ARROW_X*i, y+j)));
        }
        else
        {
            _Stroke(x-SCREEN_RISE, y-DRIVE_RISE, x+SCREEN_RISE, y-DRIVE_RISE, OUTLINE_STROKE, color);
            _Stroke(x-SCREEN_RISE, y-DRIVE_RISE, x-SCREEN_HALF, y+1, OUTLINE_STROKE, color);
            _Stroke(x+SCREEN_RISE, y-DRIVE_RISE, x+SCREEN_HALF, y+1, OUTLINE_STROKE, color);
            _Outline(x-TRAY_HALF, y, TRAY_WIDTH, SCREEN_RISE, OUTLINE_STROKE, color);
            _Box(x-SCREEN_RISE, y+ARROW_TAIL, SLOT_WIDTH, LAMP_SIZE, color);
            _Box(x+DRIVE_RISE, y+ARROW_TAIL, LAMP_SIZE, LAMP_SIZE, color);
        }
    }
}
