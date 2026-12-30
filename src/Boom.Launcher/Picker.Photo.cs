using Boom.Titles;
using SDL;
using static SDL.SDL3;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private const string PHOTO_LABEL = "Photo Mode", PHOTO_HINT = "Frame a shot and save a PNG. Shortcut during play: F8.";
    private const string PHOTO_TITLE = "PHOTO MODE", PHOTO_SAVED = "PNG saved to Screenshots", PHOTO_FAILED = "Could not save PNG";
    private const string PHOTO_ZOOM = "Zoom", PHOTO_X = "Pan X", PHOTO_Y = "Pan Y", PHOTO_ROLL = "Roll";
    private const string PHOTO_EV = "Exposure", PHOTO_FILTER = "Filter", PHOTO_HUD = "HUD", PHOTO_GRID = "Grid";
    private const string PHOTO_TIP = "Zoom in to pan", PHOTO_NO_HUD = "No separate HUD detected";
    private const string DIRECT_KEYS = "WASD or drag to move the camera", DIRECT_PAD = "Use the sticks to move the camera";
    private const string CAMERA_KEYS = "WASD   Move      Drag   Look      Space / Ctrl   Height      Wheel   FOV";
    private const string CAMERA_PAD = "Left stick   Move      Right stick   Look      Triggers   Height";
    private const string PHOTO_KEYS = "Left / Right   Select     Up / Down   Adjust", PHOTO_PAD = "D-pad   Select / Adjust";
    private const string PHOTO_SAVE = "Save PNG", PHOTO_RESET = "Reset", PHOTO_HIDE = "Hide UI", PHOTO_BACK = "Back";
    private const int PHOTO_LEFT = 32, PHOTO_RIGHT = WIDTH - PHOTO_LEFT, PHOTO_TOP = 568, PHOTO_BOTTOM = 636;
    private const int PHOTO_STEP = 152, PHOTO_GAP = 3, PHOTO_MID = PHOTO_STEP / HALVES, PHOTO_FOOT = 673;
    private const int PHOTO_SIZE = 18, PHOTO_NORMAL = 21, PHOTO_LARGE = 25, PHOTO_TOOL_LIMIT = PHOTO_STEP - 16;
    private const int PHOTO_STATUS = 2400, PHOTO_ALPHA = 219, PHOTO_STRIPE = 4;
    private const int PHOTO_RESET_X = 511, PHOTO_HIDE_X = 692, PHOTO_SAVE_X = 891, PHOTO_BACK_X = 1108;
    private const float PHOTO_KEY_SCALE = .86f;
    private static readonly string[] PHOTO_LABELS =
        [PHOTO_ZOOM, PHOTO_X, PHOTO_Y, PHOTO_ROLL, PHOTO_EV, PHOTO_FILTER, PHOTO_HUD, PHOTO_GRID];

    private TitleScene.LyricHeadings? _photoHeadings;
    private PhotoFrame? _photoFrame;
    private PhotoStudio? _studio;
    private SDL_Texture* _photoTexture;
    private (PhotoEdits Edits, bool Hud)? _renderedPhoto;
    private string _photoNotice = string.Empty;
    private ulong _noticeEnd;
    internal bool TakingPhoto => _studio != null;

    private bool _CanPhoto(int index) => InGame && index == LYRIC_INDEX && _photoFrame != null;
    private void _PreparePhotoHeadings(GameFiles? files, bool wait)
    {
        if (_photoHeadings?.Source != files)
        {
            _photoHeadings?.Dispose();
            _photoHeadings = files == null ? null : new(files,
                [PHOTO_TITLE, EDIT_PHOTO, FREE_CAMERA, .. PHOTO_LABELS, .. AXES.Select(axis => axis.Name)]);
        }

        _photoHeadings?.Update(_r, wait);
    }

    private void _PhotoHeading(float center, float top, float size, string label, uint color, float limit, Face fallback)
    {
        var area = new SDL_FRect { x = center - limit / HALVES, y = top, w = limit, h = size };
        if (_photoHeadings?.Draw(_r, label, area, BitHelper.Red(color), BitHelper.Green(color), (byte)color) == true) return;

        _Text(center, top, size, label, color, limit, fallback);
    }

    private void _OpenPhoto()
    {
        if (_photoFrame == null) return;

        _studio = new(_livePhoto ?? _photoFrame);
    }

    private void _ClosePhoto()
    {
        if (_photoTexture != null) SDL_DestroyTexture(_photoTexture);
        _photoTexture = null;
        _flight.Clear();
        _studio = null;
        _renderedPhoto = null;
        _noticeEnd = ORIGIN;
        _cameraPage = false;
    }

    private void _SavePhoto(PhotoStudio studio)
    {
        try
        {
            PhotoImage.Save(studio.Render(studio.Width, studio.Height), studio.Width, studio.Height);
            _photoNotice = PHOTO_SAVED;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _photoNotice = PHOTO_FAILED;
        }

        _noticeEnd = SDL_GetTicks() + PHOTO_STATUS;
    }

    private void _RefreshPhoto(PhotoStudio studio)
    {
        var key = (studio.Edits, studio.Hud);
        if (_renderedPhoto == key) return;

        var width = Math.Clamp((int)MathF.Round(studio.Width * (float)HEIGHT / studio.Height), STEP, studio.Width);
        var height = Math.Min(HEIGHT, studio.Height);
        var pixels = studio.Render(width, height);
        if (_photoTexture != null && (_photoTexture->w != width || _photoTexture->h != height))
        {
            SDL_DestroyTexture(_photoTexture);
            _photoTexture = null;
        }

        if (_photoTexture == null)
        {
            _photoTexture = _SnapshotTexture(pixels, width);
            if (_photoTexture != null) _renderedPhoto = key;
            return;
        }

        fixed (uint* data = pixels)
        {
            if (SDL_UpdateTexture(_photoTexture, null, (nint)data, width * PIXEL_STRIDE)) _renderedPhoto = key;
        }
    }

    private void _DrawPhoto(PhotoStudio studio, bool controller, string? shot)
    {
        _Resize();
        _RefreshPhoto(studio);
        _Box(ORIGIN, ORIGIN, _layout.Width, _layout.Height, INK);
        var scale = Math.Min((float)_layout.Width / studio.Width, (float)_layout.Height / studio.Height);
        var width = studio.Width * scale;
        var height = studio.Height * scale;
        var area = new SDL_FRect { x = (_layout.Width - width) / HALVES, y = (_layout.Height - height) / HALVES, w = width, h = height };
        if (_photoTexture != null) SDL_RenderTexture(_r, _photoTexture, null, &area);
        if (!studio.Hidden && studio.Grid) _Thirds(area);
        _Viewport(_layout.Left, _layout.Top);
        if (!studio.Hidden) _PhotoTools(studio, controller);
        if (SDL_GetTicks() < _noticeEnd) _PhotoStatus(_photoNotice);
        SDL_SetRenderViewport(_r, null);
        if (shot != null) _SaveScreenshot(shot);
        SDL_RenderPresent(_r);
    }

    private void _PhotoStatus(string message)
    {
        const int w = 348, h = 46, x = (WIDTH - w) / HALVES, top = 32, text = 40;
        _Box(x, top, w, h, INK, PHOTO_ALPHA);
        _Text(WIDTH / HALVES, text, PHOTO_NORMAL, message, PAPER, w, Face.ExtraBold);
    }

    private void _PhotoTools(PhotoStudio studio, bool controller)
    {
        const int titleWidth = 242, titleHeight = 48, titleY = 30, titleText = titleY + (titleHeight - PHOTO_LARGE) / HALVES, cameraX = 64, titleX = 179;
        const int fade = 490;
        var shift = studio.Hud ? WIDTH - titleWidth - PHOTO_LEFT * HALVES : ORIGIN;
        _Plate(PHOTO_LEFT + shift, titleY, titleWidth, titleHeight, INK, INK, -ADVANCE, opacity: PHOTO_ALPHA);
        _CameraIcon(cameraX + shift, titleY + titleHeight / HALVES, LYRIC_COLOR);
        _PhotoHeading(titleX + shift, titleText, PHOTO_LARGE, PHOTO_TITLE, WHITE, titleWidth - cameraX, Face.BlackItalic);
        _Plate(ORIGIN, fade, WIDTH, HEIGHT - fade, INK, INK, opacity: BLACK, bottomAlpha: OPAQUE);
        _CameraPageButton(controller);
        if (_cameraPage) _CameraTools();
        else Array.ForEach(PhotoStudio.TOOLS, tool =>
            _PhotoTool((int)tool, PHOTO_STEP, tool == studio.Tool, PHOTO_LABELS[(int)tool], studio.Value(tool)));
        if (_freeCamera) _FlightHint(controller);

        if (_moving is not (CameraMove.None or CameraMove.Fly)) _PhotoStatus(MOVING);
        else if (!_cameraPage && SDL_GetTicks() >= _noticeEnd) _PhotoTip(studio);
        _PhotoFooter(controller);
    }

    private void _FlightHint(bool controller)
    {
        const int hintWidth = 798, hintInset = 10;
        var hint = (_cameraPage, controller) switch
        {
            (true, true) => CAMERA_PAD,
            (true, false) => CAMERA_KEYS,
            (false, true) => DIRECT_PAD,
            (false, false) => DIRECT_KEYS
        };
        _Box(PHOTO_LEFT, CAMERA_TAB_Y, Math.Min(hintWidth, _TextWidth(hint, Face.ExtraBold) * PHOTO_SIZE / _metrics.Em)
            + hintInset * HALVES, CAMERA_TAB_H, INK, PHOTO_ALPHA);
        _Text(PHOTO_LEFT + hintInset, CAMERA_TAB_Y + hintInset, PHOTO_SIZE, hint, WHITE, hintWidth, Face.ExtraBold, true);
    }

    private void _PhotoTool(int index, float width, bool active, string name, string value)
    {
        const int labelY = PHOTO_TOP + 5, valueY = PHOTO_TOP + 28;
        var x = PHOTO_LEFT + width * index;
        var center = x + width / HALVES;
        _Box(x, PHOTO_TOP, width - PHOTO_GAP, PHOTO_BOTTOM - PHOTO_TOP, active ? PAPER : INK, (byte)(active ? OPAQUE : PHOTO_ALPHA));
        if (active) _Box(x, PHOTO_TOP, width - PHOTO_GAP, PHOTO_STRIPE, LYRIC_COLOR);
        _PhotoHeading(center, labelY, PHOTO_SIZE, name, active ? INK : QUIET, PHOTO_TOOL_LIMIT, Face.SemiBold);
        _Text(center, valueY, PHOTO_LARGE, value, active ? INK : WHITE, PHOTO_TOOL_LIMIT, Face.ExtraBold);
    }

    private void _PhotoTip(PhotoStudio studio)
    {
        if (studio.Tool == PhotoTool.Hud && _livePhoto?.Clean == null && _photoFrame?.Clean == null) _PhotoStatus(PHOTO_NO_HUD);
        if (studio.Tool is not (PhotoTool.Horizontal or PhotoTool.Vertical) || studio.Edits.Zoom > PhotoEdits.MIN_ZOOM) return;

        _PhotoStatus(PHOTO_TIP);
    }

    private void _PhotoFooter(bool controller)
    {
        const int y = PHOTO_FOOT - 14, gap = 10, limit = 108, guide = 384;
        const string reset = "R", hide = "Tab";
        void Action(int x, string key, string label, bool primary = false)
        {
            var right = _Keycap(x, PHOTO_FOOT, key, primary ? LYRIC_COLOR : WHITE, INK, PHOTO_KEY_SCALE);
            _Text(right + gap, y, PHOTO_NORMAL, label, WHITE, limit, Face.ExtraBold, true);
        }

        _Text(PHOTO_LEFT, y, PHOTO_NORMAL, controller ? PHOTO_PAD : PHOTO_KEYS, WHITE, guide, Face.ExtraBold, true);
        Action(PHOTO_RESET_X, controller ? Prompts.Label(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_NORTH) : reset, PHOTO_RESET);
        Action(PHOTO_HIDE_X, controller ? Prompts.Label(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_WEST) : hide, PHOTO_HIDE);
        Action(PHOTO_SAVE_X, _KeyLabel(controller, ControlId.Confirm), PHOTO_SAVE, true);
        Action(PHOTO_BACK_X, _KeyLabel(controller, ControlId.Back), PHOTO_BACK);
    }

    private void _Thirds(SDL_FRect area)
    {
        const int count = 3, line = 1, alpha = 117;
        Enumerable.Range(STEP, count - STEP).ToList().ForEach(i =>
        {
            _Box(area.x + area.w * i / count, area.y, line, area.h, WHITE, alpha);
            _Box(area.x, area.y + area.h * i / count, area.w, line, WHITE, alpha);
        });
    }

    private void _CameraIcon(float x, float y, uint color)
    {
        const int half = 15, rise = 10, border = 3, lens = 6, prism = 5;
        _Outline(x - half, y - rise, half * HALVES, rise * HALVES, border, color);
        _Box(x - prism, y - rise - border, prism * HALVES, border, color);
        _Plate(x - lens, y - lens, lens * HALVES, lens * HALVES, color, color, radius: lens);
    }
}
