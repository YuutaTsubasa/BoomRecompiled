namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private const string BACKGROUND_LABEL = "Background", TOGGLE_LABEL = "Toggle";
    private const string OPTION_NOTE = "Applies to all games when neither game window has focus.";
    private const string OPTIONS_SCOPE = "DESKTOP   /   ALL GAMES";
    private const int SCOPE_X = 997, SCOPE_Y = 184, SCOPE_WIDTH = 435;
    private static readonly string[] BACKGROUND_OPTIONS = ["Mute in background", "Pause in background"];

    private static string _ExtraAction(ExtraPages extra) => extra.CanRestore ? RESTORE_LABEL : TOGGLE_LABEL;

    private void _DrawBackgroundOptions(ExtraPages extra, uint accent)
    {
        if (!ShowingUnlock) _Text(SCOPE_X, SCOPE_Y, HEAD_SIZE, OPTIONS_SCOPE, QUIET, SCOPE_WIDTH, Face.ExtraBold);
        int row = ORIGIN;
        Array.ForEach(BACKGROUND_OPTIONS, label =>
        {
            bool active = row == extra.Row;
            bool enabled = extra.Options[row];
            int y = HISTORY_Y + row++ * HISTORY_STEP;
            uint color = active ? INK : WHITE;
            _Box(GUIDE_X, y, GUIDE_WIDTH, HISTORY_H, active ? PAPER : INK, PANEL_ALPHA);
            if (active) _Box(GUIDE_X, y, SECTION_GAP, HISTORY_H, accent);
            _Text(HISTORY_X, y + HISTORY_PAD, HISTORY_SIZE, label, color, alignLeft: true);
            _Text(HISTORY_STATUS, y + HISTORY_PAD, HISTORY_SIZE, enabled ? MOD_ON : MOD_OFF, color, face: Face.ExtraBold);
        });
        _Text(GUIDE_X, HISTORY_Y + row * HISTORY_STEP + HISTORY_PAD, NOTE_SIZE, extra.Message ?? OPTION_NOTE,
            extra.Message == null ? QUIET : accent, GUIDE_WIDTH, alignLeft: true);
    }
}
