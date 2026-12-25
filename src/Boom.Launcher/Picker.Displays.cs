using static SDL.SDL3;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    public bool Dual { private get; set; }
    public DisplayPair Displays { private get; set; }
    private const string AUTO_LABEL = "Auto", MISSING_DISPLAY = " (offline)";
    private const string RESOLUTION_FORMAT = "#{0}   {1}×{2}", SWAP_SHORTCUT = "F4";
    private const string MAIN_DISPLAY = "Main Display", TOUCH_DISPLAY = "Touch Display", SWAP_LABEL = "Swap Screens";
    private const string SINGLE_DISPLAY_NOTE = "Connect a second display for dual fullscreen.";
    private string[] _displayLabels = _DisplayLabels();

    private static string[] _DisplayLabels() => DisplayList.Read().Select((id, index) =>
    {
        var mode = SDL_GetCurrentDisplayMode(id);
        int number = index + STEP;
        return mode == null ? number.ToString() : string.Format(RESOLUTION_FORMAT, number, mode->w, mode->h);
    }).ToArray();

    public void RefreshDisplays() => _displayLabels = _DisplayLabels();

    private string _DisplayLabel(int number)
    {
        if (number <= 0) return AUTO_LABEL;

        return number <= _displayLabels.Length ? _displayLabels[number - STEP] : number + MISSING_DISPLAY;
    }

    private void _DualPreview(int selected, bool ready, bool tv)
    {
        const int x = 840, y = 244, step = 194, width = 176, height = 99;
        const int topWidth = 165, bottomWidth = 132, stem = 12, stand = 70, rise = 18;
        const int labelY = 204, captionY = 382;
        void Monitor(int left, int w, bool pad)
        {
            var center = left + width / HALVES;
            _Text(center, labelY, SMALL_SIZE, pad ? TOUCH_DISPLAY : MAIN_DISPLAY, _Accent(selected), width, Face.ExtraBold);
            _Text(center, captionY, SMALL_SIZE, _DisplayLabel(pad ? Displays.Touch : Displays.Main), WHITE, width, Face.ExtraBold);
            _Box(left-BORDER, y-BORDER, width+PREVIEW_BORDER_GROWTH, height+PREVIEW_BORDER_GROWTH, QUIET);
            _Box(left, y, width, height, PREVIEW_BLACK);
            _Screen(selected, ready, left+(width-w)/HALVES, y, w, height, pad);
            _Box(left+(width-stem)/HALVES, y+height, stem, rise, QUIET);
            _Box(left+(width-stand)/HALVES, y+height+rise, stand, STROKE, QUIET);
        }

        Monitor(x, tv ? width : topWidth, false);
        Monitor(x+step, tv ? width : bottomWidth, true);
    }
}
