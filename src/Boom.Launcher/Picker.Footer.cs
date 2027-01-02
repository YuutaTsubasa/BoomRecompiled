using SDL;
using static SDL.SDL3;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private string _ActionCaption(int selected, bool ready)
    {
        if (Mods is { Actions: false, Current: { Error: null } entry }) return entry.Enabled ? DISABLE_MOD : ENABLE_MOD;

        if (Page is Page.Settings or Page.Mods) return CONFIRM_LABEL;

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
        void Prompt(int x, string key, string label, bool primary = false) =>
            _FooterPrompt(x, key, label, primary ? _Accent(selected) : WHITE);

        if (Mods is { Conflict: not null } details)
        {
            Prompt(NAV_KEY, _KeyLabel(controller, GAMEPAD_ARROWS, ARROW_KEYS), SHARED_FILES);
            if (details.ProviderPages > STEP) Prompt(CHANGE_KEY, ADJUST_KEYS, MOD_PROVIDERS);
            Prompt(BACK_KEY, _KeyLabel(controller, ControlId.Back), BACK_LABEL);
            return;
        }

        if (Extras is { } extra)
        {
            Prompt(NAV_KEY, _KeyLabel(controller, GAMEPAD_ARROWS, ARROW_KEYS), NAVIGATE_LABEL);
            Prompt(CHANGE_KEY, ADJUST_KEYS, SECTION_LABEL);
            if (!InGame) Prompt(GAME_KEY, _KeyLabel(controller, ControlId.Game), FOOTER_BAR_GAME_LABEL);
            if (extra.Actionable) Prompt(CONFIRM_KEY, _KeyLabel(controller, ControlId.Confirm), _ExtraAction(extra), true);
            Prompt(BACK_KEY, _KeyLabel(controller, ControlId.Back), _BackCaption());
            return;
        }

        _MainPrompts(selected, controller, ready);
    }

    private bool _ShowConfirm(int selected) => Page != Page.Extras && !_PausedSetting(selected);

    private void _MainPrompts(int selected, bool controller, bool ready)
    {
        void Prompt(int x, string key, string label, bool primary = false) =>
            _FooterPrompt(x, key, label, primary ? _Accent(selected) : WHITE);

        Prompt(NAV_KEY, _KeyLabel(controller, GAMEPAD_ARROWS, ARROW_KEYS), Page is Page.Settings or Page.Mods ? NAVIGATE_LABEL : CHOOSE_LABEL);
        if (Mods is { Current: not null } mods) Prompt(CHANGE_KEY, ADJUST_KEYS, mods.Actions ? MOD_LIST : MOD_ACTIONS);
        if (Page == Page.Games) Prompt(TAB_KEY, _KeyLabel(controller, ControlId.Settings), SETTINGS_LABEL);
        if (Page == Page.Settings && _Adjustable(selected)) Prompt(CHANGE_KEY, ADJUST_KEYS, ADJUST_LABEL);
        if (!InGame && Page != Page.Games) Prompt(GAME_KEY, _KeyLabel(controller, ControlId.Game), FOOTER_BAR_GAME_LABEL);
        if (_ShowConfirm(selected)) Prompt(CONFIRM_KEY, _KeyLabel(controller, ControlId.Confirm), _ActionCaption(selected, ready), true);
        if (Page == Page.Games && MobileHost.Ios) return;

        Prompt(BACK_KEY, _KeyLabel(controller, ControlId.Back), _BackCaption());
    }

    private void _FooterPrompt(int x, string key, string label, uint fill)
    {
        float left = _Keycap(x, KEY_MID, key, fill) + HINT_GAP;
        _Text(left, FOOTER_BAR_LABEL_TOP, FOOTER_BAR_LABEL_SIZE, label, WHITE,
            x == BACK_KEY ? WIDTH - left - HINT_GAP : FOOTER_BAR_LABEL_LIMIT, alignLeft: true);
    }

    private string _BackCaption()
    {
        if (Page == Page.Games) return QUIT_LABEL;

        if (FromSettings || Editor is { MouseOpen: true } or { Capturing: true }) return BACK_LABEL;

        return InGame ? RESUME_LABEL : BACK_TO_GAMES;
    }

    private void _Hint(int x, string key, string caption, uint fill = WHITE)
    {
        float right = _Keycap(x, KEY_Y, key, fill);
        _Text(right + HINT_GAP, HINT_TOP, HINT_SIZE, caption, alignLeft: true);
    }

    private float _Keycap(float x, float y, string label, uint fill = WHITE, uint ink = INK,
        float scale = STEP, int maxWidth = MAX_KEY_WIDTH, PromptStyle? style = null)
    {
        float radius = ROUND_RADIUS * scale;
        float height = KEY_HEIGHT * scale;
        if ((style ?? Prompts.Style) == PromptStyle.PlayStation && label is ButtonPrompts.CIRCLE or ButtonPrompts.CROSS or ButtonPrompts.SQUARE or ButtonPrompts.TRIANGLE)
        {
            _Plate(x-radius, y-radius, height, height, fill, fill, radius: radius);
            _Symbol(x, y, label, ink, scale);
            return x + radius;
        }

        float w = scale * (label.Length == SINGLE_CHAR ? SINGLE_WIDTH :
            Math.Clamp(PADDING + label.Length * CHAR_WIDTH, KEYCAP_MIN_WIDTH, maxWidth));
        float r = label.Length == SINGLE_CHAR ? radius : CORNER_RADIUS * scale;
        _Plate(x-w/HALVES, y-radius, w, height, fill, fill, radius: r);
        _Text(x, y-CHAR_WIDTH*scale, KEYCAP_LABEL_SIZE*scale, label, ink, w-MARGIN*scale, Face.ExtraBold);
        return x + w / HALVES;
    }

    private void _FooterViewport(int fade, byte alpha)
    {
        SDL_SetRenderViewport(_r, null);
        _Plate(ORIGIN, _layout.Height - fade, _layout.Width, fade, ORIGIN, ORIGIN, opacity: ORIGIN, bottomAlpha: alpha);
        _Viewport(_layout.Left, _layout.FooterOffset);
    }
}
