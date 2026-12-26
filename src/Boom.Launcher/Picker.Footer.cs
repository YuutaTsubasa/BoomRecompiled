using SDL;
using static SDL.SDL3;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private string _ActionCaption(int selected, bool ready)
    {
        if (Page == Page.Settings) return CONFIRM_LABEL;

        if (ready && NeedsBuild[selected]) return BuildIndex == selected || Queued[selected] ? WAIT : PREPARE;

        if (ready) return PLAY_LABEL;

        return MobileHost.Active ? IMPORT_LABEL : CHOOSE_ROM_LABEL;
    }

    private string _KeyLabel(bool controller, ControlId id) =>
        _KeyLabel(controller, Prompts.Label(MenuControls.Pad(id)), KeyName(MenuControls.Key(id)));

    private const string PAIR_SEPARATOR = " / ";
    private const int MAX_KEY_WIDTH = 89;
    private string _KeyPair(ControlId first, ControlId second) =>
        KeyName(GameControls.Key(first)) + PAIR_SEPARATOR + KeyName(GameControls.Key(second));

    private string _Movement(bool tv)
    {
        ControlId[] directions = [ControlId.MoveUp, ControlId.MoveLeft, ControlId.MoveDown, ControlId.MoveRight];
        var defaults = ControlMap.Gameplay(tv);
        if (directions.All(id => GameControls.Key(id) == defaults.Key(id))) return tv ? MOVEMENT_KEYS : ARROW_KEYS;

        return string.Join(PAIR_SEPARATOR, directions.Select(id => KeyName(GameControls.Key(id))));
    }

    private static string _KeyLabel(bool controller, string button, string key)
    {
        if (controller) return button;

        return MobileHost.Active ? TAP : key;
    }

    private void _FooterBar(int selected, bool controller, bool ready)
    {
        _FooterViewport(FOOTER_FADE, FOOTER_OPACITY);
        void Prompt(int x, string key, int labelX, string label, bool primary = false)
        {
            _Keycap(x, KEY_MID, key, primary ? _Accent(selected) : WHITE);
            _Text(labelX, FOOTER_BAR_LABEL_TOP, FOOTER_BAR_LABEL_SIZE, label, WHITE, FOOTER_BAR_LABEL_LIMIT);
        }

        Prompt(NAV_KEY, _KeyLabel(controller, GAMEPAD_ARROWS, ARROW_KEYS), NAV_LABEL, Page == Page.Settings ? NAVIGATE_LABEL : CHOOSE_LABEL);
        if (Page == Page.Games) Prompt(TAB_KEY, _KeyLabel(controller, ControlId.Settings), TAB_LABEL, SETTINGS_LABEL);
        if (Page == Page.Settings && _row != _RowCount(selected) - 1) Prompt(CHANGE_KEY, ADJUST_KEYS, FOOTER_BAR_CHANGE_LABEL, ADJUST_LABEL);
        if (!InGame && Page != Page.Games) Prompt(GAME_KEY, _KeyLabel(controller, ControlId.Game), GAME_LABEL, FOOTER_BAR_GAME_LABEL);
        if (Page != Page.Extras) Prompt(CONFIRM_KEY, _KeyLabel(controller, ControlId.Confirm), FOOTER_BAR_CONFIRM_LABEL, _ActionCaption(selected, ready), true);
        if (Page == Page.Games && MobileHost.Ios) return;

        Prompt(BACK_KEY, _KeyLabel(controller, ControlId.Back), FOOTER_BAR_BACK_LABEL, Page == Page.Games
            ? QUIT_LABEL
            : InGame
                ? RESUME_LABEL
                : BACK_LABEL);
    }

    private void _Hint(int x, string key, string caption, uint fill = WHITE)
    {
        float right = _Keycap(x, KEY_Y, key, fill);
        _Text(right + HINT_GAP, HINT_TOP, HINT_SIZE, caption, alignLeft: true);
    }

    private float _Keycap(float x, float y, string label, uint fill = WHITE)
    {
        if (Prompts.Style == PromptStyle.PlayStation && label is ButtonPrompts.CIRCLE or ButtonPrompts.CROSS or ButtonPrompts.SQUARE or ButtonPrompts.TRIANGLE)
        {
            _Plate(x-ROUND_RADIUS, y-ROUND_RADIUS, KEY_HEIGHT, KEY_HEIGHT, fill, fill, radius: ROUND_RADIUS);
            _Symbol(x, y, label, INK);
            return x + ROUND_RADIUS;
        }

        float w = label.Length == SINGLE_CHAR ? SINGLE_WIDTH : Math.Clamp(PADDING + label.Length * CHAR_WIDTH, KEYCAP_MIN_WIDTH, MAX_KEY_WIDTH);
        float r = label.Length == SINGLE_CHAR ? ROUND_RADIUS : CORNER_RADIUS;
        _Plate(x-w/HALVES, y-ROUND_RADIUS, w, KEY_HEIGHT, fill, fill, radius: r);
        _Text(x, y-CHAR_WIDTH, KEYCAP_LABEL_SIZE, label, INK, w-MARGIN, Face.ExtraBold);
        return x + w / HALVES;
    }

    private void _FooterViewport(int fade, byte alpha)
    {
        SDL_SetRenderViewport(_r, null);
        _Plate(ORIGIN, _layout.Height - fade, _layout.Width, fade, ORIGIN, ORIGIN, opacity: ORIGIN, bottomAlpha: alpha);
        _Viewport(_layout.Left, _layout.FooterOffset);
    }
}
