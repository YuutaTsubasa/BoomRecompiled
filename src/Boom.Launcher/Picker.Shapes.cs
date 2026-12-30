using SDL;
using static SDL.SDL3;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private const uint INK = 0x141a1b, PAPER = 0xfff2cf, QUIET = 0xc2c3b8;
    private const int LAST_CORNER = 3, LOWER_HALF = 2, FAN_ANCHOR = 0;
    private const int CORNER_STEPS = 6, CORNER_COUNT = 4;
    private static readonly int[] SQUARE_VERTICES = Enumerable.Range(0, CORNER_COUNT).ToArray();
    private static readonly int[] ROUNDED_VERTICES = Enumerable.Range(0, CORNER_COUNT * (CORNER_STEPS + 1)).ToArray();
    private static readonly int[] CORNERS = [-1, 1];
    private static uint _Accent(int selected) => selected switch
    {
        0 => LYRIC_COLOR, CRYSTAL_INDEX => CRYSTAL_COLOR, _ => ICE_COLOR
    };
    private static SDL_FColor _Tint(uint c, byte opacity = OPAQUE) => new()
    {
        r = BitHelper.Red(c) / CHANNEL_MAX, g = BitHelper.Green(c) / CHANNEL_MAX, b = (byte)c / CHANNEL_MAX, a = opacity / CHANNEL_MAX
    };

    private void _Triangle(uint color, float x1, float y1, float x2, float y2, float x3, float y3, byte opacity = OPAQUE)
    {
        var c = _Tint(color, opacity);
        SDL_Vertex* v = stackalloc SDL_Vertex[TRIANGLE_SIZE];
        v[0] = new() { position = new() { x = x1, y = y1 }, color = c };
        v[MIDDLE_VERTEX] = new() { position = new() { x = x2, y = y2 }, color = c };
        v[LAST_VERTEX] = new() { position = new() { x = x3, y = y3 }, color = c };
        SDL_RenderGeometry(_r, null, v, TRIANGLE_SIZE, null, NO_INDICES);
    }

    private void _Plate(float x, float y, float w, float h, uint upper, uint lower,
        float lean = 0, float radius = 0, byte opacity = OPAQUE, byte? bottomAlpha = null)
    {
        int steps = radius == 0 ? SQUARE_STEPS : CORNER_STEPS;
        radius = Math.Min(radius, Math.Min(w, h) / HALVES);
        int count = (steps + 1) * CORNER_COUNT;
        SDL_Vertex* v = stackalloc SDL_Vertex[count];
        int* indices = stackalloc int[(count - LAST_VERTEX) * TRIANGLE_SIZE];
        var a = _Tint(upper, opacity);
        var b = _Tint(lower, bottomAlpha ?? opacity);
        Array.ForEach(steps == 0 ? SQUARE_VERTICES : ROUNDED_VERTICES, j =>
        {
            int quadrant = j / (steps + 1);
            var angle = (quadrant + LOWER_HALF + (j % (steps + 1)) / (float)Math.Max(steps, MIN_SEGMENTS)) * MathF.PI / HALVES;
            var (sin, cos) = MathF.SinCos(angle);
            float px = (quadrant is 0 or LAST_CORNER ? radius : w - radius) + cos * radius;
            float py = (quadrant < LOWER_HALF ? radius : h - radius) + sin * radius;
            float t = py / h;
            v[j] = new()
            {
                position = new() { x = x + px + lean * t, y = y + py },
                color = new() { r = float.Lerp(a.r, b.r, t), g = float.Lerp(a.g, b.g, t),
                    b = float.Lerp(a.b, b.b, t), a = float.Lerp(a.a, b.a, t) }
            };
            if (j < LAST_VERTEX) return;

            var offset = (j - LAST_VERTEX) * TRIANGLE_SIZE;
            indices[offset] = FAN_ANCHOR;
            indices[offset + 1] = j - 1;
            indices[offset + LAST_VERTEX] = j;
        });
        SDL_RenderGeometry(_r, null, v, count, indices, (count - LAST_VERTEX) * TRIANGLE_SIZE);
    }

    private void _Brush(float x, float y, float width, float height, uint color)
    {
        float end = x + width;
        float cut = Math.Min(CUT_LIMIT, height * SLICE);
        _Plate(x, y, width, height, color, color, -cut);
        _Triangle(color, x, y, x + width*UPPER_REACH, y, x + width*UPPER_START, y-height*TOP_RISE);
        _Triangle(color, end-1, y, end+cut*TIP_REACH, y-height*TIP_RISE, end-cut, y+height*TIP_DROP);
        _Triangle(color, end-cut-CUT_GAP, y+height, end+cut*LOWER_REACH, y+height*LOWER_RISE, end-cut, y+height*LOWER_DROP);
        _Triangle(color, x+1, y, x-cut*LEFT_REACH, y+height*LEFT_RISE, x+cut, y+height*LEFT_DROP);
        _Triangle(color, x-cut, y+height, x+width*BOTTOM_REACH, y+height, x+cut, y+height*BOTTOM_DROP);
    }

    private void _Stroke(float x, float y, float xx, float yy, float thickness, uint color)
    {
        float dx = xx - x, dy = yy - y;
        float f = thickness * HALF_WIDTH / MathF.Sqrt(dx * dx + dy * dy);
        float u = dy * f, v = -dx * f;
        x += v; xx -= v; y -= u; yy += u;
        _Triangle(color, x + u, y + v, xx + u, yy + v, x - u, y - v);
        _Triangle(color, x - u, y - v, xx + u, yy + v, xx - u, yy - v);
    }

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
