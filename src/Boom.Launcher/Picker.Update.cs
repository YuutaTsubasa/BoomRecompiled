using static SDL.SDL3;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private const int UPDATE_LEFT = 340, LATER_LEFT = 650, UPDATE_WIDTH = 290, UPDATE_Y = 408;
    private const string UPDATE_TITLE = "Update available", UPDATE_VERSIONS = "Installed  v{0}     /     Available  v{1}";
    private const string NOTES = "View release notes", LATER = "Later";
    private const string UPDATE_HINT = "Opens GitHub in your browser. Nothing downloads automatically.";
    internal Version? UpdateVersion { get; set; }
    internal bool ViewNotes { get; set; }

    internal bool? UpdateAt(float x, float y)
    {
        var (px, py) = _layout.Pointer(x, y, false);
        return _DialogAt(px, py);
    }

    private static bool? _DialogAt(float px, float py)
    {
        if (py < UPDATE_Y || py >= UPDATE_Y + IMPORT_HEIGHT) return null;

        if (px >= UPDATE_LEFT && px < UPDATE_LEFT + UPDATE_WIDTH) return true;

        if (px >= LATER_LEFT && px < LATER_LEFT + UPDATE_WIDTH) return false;

        return null;
    }

    private void _DrawUpdate(Version version) => _Dialog(UPDATE_TITLE, string.Format(UPDATE_VERSIONS, LauncherVersion.Current, version),
        UPDATE_HINT, NOTES, LATER, ViewNotes);

    private void _Dialog(string title, string subtitle, string hint, string first, string second, bool active)
    {
        const int center = WIDTH / HALVES, left = 260, top = 200, width = WIDTH - left * HALVES;
        const int height = 320, line = 5, titleY = 238, titleSize = 43, versionsY = 310, hintY = 353;
        const int label = 23, caption = 18, inset = 40;
        const byte shade = 192;
        SDL_SetRenderViewport(_r, null);
        _Box(ORIGIN, ORIGIN, _layout.Width, _layout.Height, ORIGIN, shade);
        _Viewport(_layout.Left, _layout.Top);
        _Box(left, top, width, height, INK);
        _Box(left, top, width, line, LYRIC_COLOR);
        _Text(center, titleY, titleSize, title, PAPER, width, Face.BlackItalic);
        _Text(center, versionsY, label, subtitle, LYRIC_COLOR, width - inset, Face.ExtraBold);
        _Text(center, hintY, caption, hint, QUIET, width - inset);
        _DialogButton(UPDATE_LEFT, first, active);
        _DialogButton(LATER_LEFT, second, !active);
    }

    private void _DialogButton(int x, string text, bool active)
    {
        const int buttonInset = 16, label = 21, inset = 20;
        const byte idle = 24;
        if (active) _Brush(x, UPDATE_Y, UPDATE_WIDTH, IMPORT_HEIGHT, LYRIC_COLOR);
        else _Box(x, UPDATE_Y, UPDATE_WIDTH, IMPORT_HEIGHT, WHITE, idle);
        _Text(x + UPDATE_WIDTH / HALVES, UPDATE_Y + buttonInset, label, text, active ? INK : WHITE, UPDATE_WIDTH - inset, Face.ExtraBold);
    }
}
