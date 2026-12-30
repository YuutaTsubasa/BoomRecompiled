namespace Boom.Launcher;

internal enum PhotoTool { Zoom, Horizontal, Vertical, Roll, Exposure, Filter, Hud, Grid }

internal sealed class PhotoStudio(PhotoFrame initial)
{
    private PhotoFrame _frame = initial;
    private const float INCREMENT = .1f, EV_STEP = .25f, ANGLE_STEP = 2, CENTER = 0, EDGE = 1;
    private const string ON = "On", OFF = "Off", ORIGINAL = "Original", MONO = "Mono", WARM = "Warm", COOL = "Cool";
    private const string MAGNIFY = "0.0'x'", POSITION = "+0%;-0%;0%", ANGLE = "0' deg'", EV = "+0.00;-0.00;0.00";
    private const string UNAVAILABLE = "N/A";
    private static readonly string[] FILTERS = [ORIGINAL, MONO, WARM, COOL];
    internal static readonly PhotoTool[] TOOLS = Enum.GetValues<PhotoTool>();
    internal PhotoEdits Edits { get; private set; } = new();
    internal PhotoTool Tool { get; set; }
    internal bool Grid { get; private set; }
    internal bool Hidden { get; set; }
    private bool _showHud;
    internal bool Hud => _showHud || _frame.Clean == null;
    internal void Replace(PhotoFrame next) => _frame = next;

    internal int Width => _frame.ViewWidth;
    internal int Height => _frame.Height;

    internal void Reset()
    {
        Grid = Hidden = false;
        Edits = new();
        _showHud = false;
        Tool = PhotoTool.Zoom;
    }

    internal string Value(PhotoTool tool) => tool switch
    {
        PhotoTool.Zoom => Edits.Zoom.ToString(MAGNIFY),
        PhotoTool.Horizontal => Edits.PanX.ToString(POSITION),
        PhotoTool.Vertical => Edits.PanY.ToString(POSITION),
        PhotoTool.Roll => Edits.Roll.ToString(ANGLE),
        PhotoTool.Exposure => Edits.Exposure.ToString(EV),
        PhotoTool.Filter => FILTERS[Edits.Filter],
        PhotoTool.Hud when _frame.Clean == null => UNAVAILABLE,
        PhotoTool.Hud => Hud ? ON : OFF,
        PhotoTool.Grid => Grid ? ON : OFF,
        _ => throw new ArgumentOutOfRangeException(nameof(tool))
    };

    private static int _Wrap(int value, int delta, int count) => (value + Math.Sign(delta) + count) % count;
    internal void Select(int delta) => Tool = TOOLS[_Wrap((int)Tool, delta, TOOLS.Length)];

    internal void Adjust(int delta)
    {
        if (Tool == PhotoTool.Grid) Grid = !Grid;
        if (Tool == PhotoTool.Hud && _frame.Clean != null) _showHud = !_showHud;
        var step = Math.Sign(delta);
        Edits = Tool switch
        {
            PhotoTool.Zoom => _Zoom(step),
            PhotoTool.Horizontal => Edits with { PanX = _Shift(Edits.PanX, step * INCREMENT) },
            PhotoTool.Vertical => Edits with { PanY = _Shift(Edits.PanY, step * INCREMENT) },
            PhotoTool.Roll => Edits with { Roll = Math.Clamp(Edits.Roll + step * ANGLE_STEP, -PhotoEdits.MAX_ROLL, PhotoEdits.MAX_ROLL) },
            PhotoTool.Exposure => Edits with { Exposure = Math.Clamp(Edits.Exposure + step * EV_STEP, -PhotoEdits.MAX_EXPOSURE, PhotoEdits.MAX_EXPOSURE) },
            PhotoTool.Filter => Edits with { Filter = _Wrap(Edits.Filter, step, FILTERS.Length) },
            _ => Edits
        };
    }

    private PhotoEdits _Zoom(int step)
    {
        var zoom = Math.Clamp(Edits.Zoom + step * INCREMENT, PhotoEdits.MIN_ZOOM, PhotoEdits.MAX_ZOOM);
        return zoom <= PhotoEdits.MIN_ZOOM ? Edits with { Zoom = zoom, PanX = CENTER, PanY = CENTER } : Edits with { Zoom = zoom };
    }

    private float _Shift(float current, float delta) =>
        Edits.Zoom <= PhotoEdits.MIN_ZOOM ? CENTER : Math.Clamp(current + delta, -EDGE, EDGE);

    internal void Drag(float x, float y)
    {
        if (Edits.Zoom <= PhotoEdits.MIN_ZOOM) return;

        const float span = EDGE * 2;
        var scale = span / (Edits.Zoom - PhotoEdits.MIN_ZOOM);
        Edits = Edits with { PanX = _Shift(Edits.PanX, -x * scale), PanY = _Shift(Edits.PanY, -y * scale) };
    }

    private uint[] _Source => Hud ? _frame.Pixels : _frame.Clean ?? _frame.Pixels;
    internal uint[] Preview(int width, int height) =>
        Edits == new PhotoEdits() && width == _frame.Width && height == Height && Width == width
            ? _Source : Render(width, height);

    internal uint[] Render(int width, int height) =>
        PhotoImage.Render(_Source, _frame.Width, Height, Edits, width, height, Width);
}
