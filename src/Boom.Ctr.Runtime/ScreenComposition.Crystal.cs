namespace Boom.Ctr;

internal static partial class ScreenComposition
{
    private static readonly Rect INSCRIPTION = new(75, 0, 148, 240), BRASS_EDGE = new(0, 0, 35, 240);
    private static readonly Rect DIAL = new(34, 83, 252, 50);
    private const int PANEL_TEXT = 35, RUNE_PIXELS = 380, BRASS_PIXELS = 55;
    private const int DIAL_PIXELS = 160, LIGHT_PIXELS = 9, LIGHT_BLUE = 150, LIGHT_GREEN = 145;

    private static readonly Rect PAGE_LEFT = new(0, 180, 60, 60), PAGE_RIGHT = new(260, 180, 60, 60);
    private static readonly Rect PAGE_BACK = new(186, 180, 60, 60), GRID = new(0, 0, 320, 164);

    private static readonly Rect PAGE_GAP = new(62, 176, 58, 62);
    private const int PAGE_PIXELS = 75, GAP_BLUE = 20, GRID_BLUE = 120, RAIL_RED = 155, RAIL_DARK = 45, RAIL_PIXELS = 100;

    private const int GALLERY_WIPE = 60;
    private static readonly Rect FILM = new(26, 88, 60, 72), MUSIC = new(130, 88, 60, 72), COMIC = new(234, 88, 60, 72);
    private static readonly Rect SHACK_PLANK = new(20, 175, 240, 30);
    private const int PLANK_WOOD = 200;
    private static long _lastGallery = NO_SCENE;

    private static readonly Rect PAUSE_HEADER = new(0, 0, 400, 52), PAUSE_BODY = new(0, 108, 400, 120);
    private const int HEADER_BLUE = 32, HEADER_SAMPLES = 720, BODY_SAMPLES = 1400, BLUE_RATIO = 2;
    private static readonly Rect PAUSE_GLOW = new(185, 105, 20, 12), PAUSE_LEFT = new(12, 10, 44, 24), PAUSE_RIGHT = new(344, 10, 44, 24);
    private static readonly Rect PAUSE_CENTER = new(180, 90, 40, 56), PAUSE_SHADOW = new(300, 168, 92, 56);
    private const int PAUSE_RAYS = 56, PAUSE_INK = 240, PAUSE_RED = 40, PAUSE_BLUE = 110;
    private static readonly Rect PAUSE_SELECT = new(46, 215, 78, 22), PAUSE_BACK = new(210, 215, 64, 22);
    private const int PAUSE_LABEL_PIXELS = 12;
    private static readonly Rect SPEECH_BORDER = new(16, 188, 368, 8);
    private const int PAUSE_LIGHTS = 6, PAUSE_BLUES = 12, PANEL_BLUES = 28, PAUSE_GREEN_LIMIT = 200, BORDER_PIXELS = 90;
    private const int PINK_RED = 230, PINK_MIN = 110, PINK_MAX = 190;
    private static readonly Rect BURROW_SHARD = new(38, 65, 70, 72);
    private const int BURROW_PIXELS = 32;
    private static readonly Rect REPLAY_BACKGROUND = new(0, 96, 260, 144);
    private const int REPLAY_DARK = 2100;

    private static bool _ReplayExit(uint[] bottom) =>
        !FireAndIce && Mode == ScreenMode.Single && !Linked &&
        Count(bottom, BOTTOM.W, EXIT, _Blue) > EXIT_BLUE_MIN &&
        Count(bottom, BOTTOM.W, REPLAY_BACKGROUND, static p => !BitHelper.HasAny(p, DARK_MASK), COARSE) >= REPLAY_DARK;

    private static bool _Shard(uint pixel) =>
        _Red(pixel) > SHARD_RED && _BlueChannel(pixel) > SHARD_BLUE && _Green(pixel) < SHARD_GREEN;

    private static Layer[] _CrystalBuilding(uint[] bottom) =>
        Count(bottom, BOTTOM.W, BURROW_SHARD, _Shard, COARSE) >= BURROW_PIXELS ? BURROW : CRYSTAL_MAP;

    private static bool _PauseLayout(Layer[] layers) => layers == CRYSTAL_PAUSE || layers == CRYSTAL_MOVES;
    private static bool _PauseShadow(uint p) => _Red(p) < PAUSE_RED && _BlueChannel(p) < PAUSE_BLUE;

    private static Layer[]? _PauseOpening(uint[] top, uint[] bottom)
    {
        bool Label(Rect area) => Count(bottom, BOTTOM.W, area, _White, COARSE) >= PAUSE_LABEL_PIXELS;
        bool Button(Rect area) => Count(bottom, BOTTOM.W, area, _Blue, COARSE) >= PAGE_PIXELS;
        return (Widen || _scene == CRYSTAL_PAUSE) &&
               Label(PAUSE_SELECT) && Label(PAUSE_BACK) && Button(PAGE_LEFT) && Button(PAGE_RIGHT) &&
               !_StageVisible(top) && Count(top, TOP.W, PAUSE_SHADOW, _PauseShadow, COARSE) >= PAUSE_INK
            ? CRYSTAL_PAUSE : null;
    }

    private static Layer[]? _CrystalPause(uint[] top)
    {
        int Samples(Rect area, Func<uint, bool> test) => Count(top, TOP.W, area, test, COARSE);
        static bool PauseBlue(uint p) => _Blue(p) && _Green(p) < PAUSE_GREEN_LIMIT;
        static bool Navy(uint p) => _BlueChannel(p) > HEADER_BLUE && _BlueChannel(p) > _Red(p) * BLUE_RATIO;
        if (_PauseLayout(_scene) && !_StageVisible(top))
        {
            if (Samples(PAUSE_CENTER, _White) >= PAUSE_RAYS) return CRYSTAL_PAUSE;

            if (Samples(PAUSE_HEADER, Navy) >= HEADER_SAMPLES && Samples(PAUSE_BODY, _PauseShadow) >= BODY_SAMPLES)
                return CRYSTAL_MOVES;
        }

        if (_scene == SLINGSHOT_FLIGHT || Samples(PAUSE_GLOW, _White) < PAUSE_LIGHTS || Widen && _StageVisible(top)) return null;

        var corners = Math.Min(Samples(PAUSE_LEFT, PauseBlue), Samples(PAUSE_RIGHT, PauseBlue));
        if (corners >= PAUSE_BLUES && Samples(PAUSE_CENTER, _White) >= PAUSE_RAYS &&
            Samples(PAUSE_SHADOW, _PauseShadow) >= PAUSE_INK) return CRYSTAL_PAUSE;

        return corners >= PANEL_BLUES ? ADVENTURE : null;
    }

    private static Layer[]? _CrystalDialogue(uint[] top)
    {
        static bool Pink(uint p) => _Red(p) >= PINK_RED && _Green(p) is >= PINK_MIN and <= PINK_MAX &&
            _BlueChannel(p) is >= PINK_MIN and <= PINK_MAX;
        return Count(top, TOP.W, SPEECH_BORDER, Pink, COARSE) >= BORDER_PIXELS ? STORY : null;
    }

    private static bool _ObserveCrystal(uint[] top, uint[] bottom, long frame)
    {
        bool single = Mode == ScreenMode.Single && !Linked;
        if (!single) RaceLayout.Finish = RaceLayout.Results = NO_SCENE;
        if (single && _RaceTrack(bottom))
        {
            _lastLevel = frame;
            _lastMenu = _lastMap = NO_SCENE;
            RaceLayout.Results = NO_SCENE;
            _scene = _RaceHud(top, bottom, frame);
            return true;
        }

        var panel = single ? _CrystalResults(top, bottom, frame) : null;
        if (panel is not null) RaceLayout.Results = frame;
        if (single) panel ??= _AfterResults(top, bottom, frame) ?? _CrystalPause(top) ??
                             _PauseOpening(top, bottom) ?? _CrystalDialogue(top);
        if (panel is null && _CrystalOverworld(top)) panel = _CrystalMap(bottom);
        if (panel is null && single && _CrystalStageTransition(top, bottom))
        {
            _lastLevel = frame;
            return false;
        }

        panel ??= _CrystalPanel(top, bottom, frame);
        if (panel is null) return false;

        _lastLevel = _lastMenu = NO_SCENE;
        _lastMap = panel == ADVENTURE || _PauseLayout(panel) ? NO_SCENE : frame;
        _scene = panel;
        return true;
    }

    private static bool _CrystalStageTransition(uint[] top, uint[] bottom) =>
        (_StageVisible(top) || _scene == StageHud.CRYSTAL_PAGE) &&
        (_PauseLayout(_scene) || _StagePage(bottom, false) is not null);

    private static Layer[] _CrystalMap(uint[] bottom)
    {
        bool content = Count(bottom, BOTTOM.W, BOTTOM, static p =>
            _Red(p) > MAP_RED || _BlueChannel(p) > MAP_BLUE || _Green(p) > MAP_GREEN, COARSE) >= MAP_PIXELS;
        return content ? CRYSTAL_MAP : TRANSITION;
    }

    private static Layer[]? _CrystalPanel(uint[] top, uint[] bottom, long frame)
    {
        bool Button(Rect area) => Count(bottom, BOTTOM.W, area, _Blue, COARSE) >= PAGE_PIXELS;
        bool grid = Button(PAGE_BACK) && Button(PAGE_LEFT) && Button(PAGE_RIGHT) &&
            Count(bottom, BOTTOM.W, PAGE_GAP, _Blue, COARSE) < GAP_BLUE;
        bool shack = !grid && Button(FILM) && Button(MUSIC) && Button(COMIC) &&
            Count(bottom, BOTTOM.W, SHACK_PLANK, _Wood, COARSE) >= PLANK_WOOD;
        if (grid || shack)
        {
            _lastGallery = frame;
            return ADVENTURE;
        }

        static bool Red(uint p) => _Red(p) > RAIL_RED && _BlueChannel(p) < RAIL_DARK && _Green(p) < RAIL_DARK;
        if (Count(bottom, BOTTOM.W, DIAL, _Wood, COARSE) >= DIAL_PIXELS &&
            Count(bottom, BOTTOM.W, GRID, Red, COARSE) >= RAIL_PIXELS)
            return TOY_SHOP;

        if (_scene == ADVENTURE && frame - _lastGallery is >= EMPTY and <= GALLERY_WIPE &&
            !_ComicControls(bottom)) return ADVENTURE;

        return _scene != MENU && _StoryTablet(bottom) && !_StageControls(top, bottom) ? STORY : null;
    }

    private static bool _StageControls(uint[] top, uint[] bottom) => Widen && _StageVisible(top) &&
        (_ControlsVisible(bottom) || Count(bottom, BOTTOM.W, EXIT, _Blue) > EXIT_BLUE_MIN);

    private static bool _StoryTablet(uint[] bottom)
    {
        static bool Light(uint p) => _BlueChannel(p) > LIGHT_BLUE && _Green(p) > LIGHT_GREEN && _Red(p) < BUTTON_RED;
        int Samples(Rect area, Func<uint, bool> test) => Count(bottom, BOTTOM.W, area, test, COARSE);

        if (Samples(INSCRIPTION, _White) >= PANEL_TEXT) return false;

        if (Samples(DIAL, _Wood) >= DIAL_PIXELS)
            return Samples(PAGE_LEFT, _Blue) < PAGE_PIXELS && Samples(DIAL, Light) >= LIGHT_PIXELS;

        return Samples(BRASS_EDGE, _Wood) >= BRASS_PIXELS && Samples(INSCRIPTION, _Blue) >= RUNE_PIXELS;
    }
}
