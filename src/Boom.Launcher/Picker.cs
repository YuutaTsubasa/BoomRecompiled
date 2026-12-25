using System.Text.Json;
using SDL;
using static SDL.SDL3;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker : IDisposable
{
    private enum Face { SemiBold, ExtraBold, BlackItalic }
    private readonly record struct Metrics(int Em, int Cell, int Columns, int Pad, int Baseline, string Letters, float[] Advance);

    public const int WIDTH = ScreenLayout.CANVAS_WIDTH, HEIGHT = ScreenLayout.CANVAS_HEIGHT;
    public static int Width => WIDTH;
    public static int Height => HEIGHT;
    private const int FOOTER = PickerLayout.FOOTER;
    private const uint WHITE = 0xfffaf0;
    private readonly SDL_Renderer* _r;
    private readonly SDL_Texture* _font;
    private readonly SDL_Texture* _canvas;
    private PickerLayout _layout;
    private readonly SDL_Texture*[] _art = new SDL_Texture*[Game.All.Length];
    private readonly Metrics _metrics;
    private readonly float[] _widths = [WIDTH * ACTIVE_FRACTION, WIDTH * IDLE_FRACTION, WIDTH * IDLE_FRACTION];
    private ulong _last;

    partial void _UpdateMedia(GameFiles?[] files, int selected, bool shot);
    partial void _DrawMedia(int index, SDL_FRect panel, ref bool rendered, bool scenery = false, float expansion = 0);
    partial void _AdvanceTitle(int index);
    partial void _DrawBrand(int index, ref bool rendered);
    partial void _PauseMedia(bool release);
    partial void _ResetMedia(int index);

    public void Pause(bool release = false) => _PauseMedia(release);

    public void Rebind(int index)
    {
        _ResetMedia(index);
        if (_art[index] != null) SDL_DestroyTexture(_art[index]);
        _art[index] = null;
    }

    public Picker(SDL_Renderer* renderer)
    {
        _r = renderer;
        _Resize();
        var dir = Path.Combine(AppContext.BaseDirectory, FONT_DIRECTORY);
        _metrics = JsonSerializer.Deserialize<Metrics>(File.ReadAllText(Path.Combine(dir, FONT_METRICS)))!;
        var surface = SDL_LoadPNG(Path.Combine(dir, FONT_IMAGE));
        if (surface == null) throw new InvalidOperationException(SDL_GetError());

        _font = SDL_CreateTextureFromSurface(renderer, surface);
        SDL_DestroySurface(surface);
        SDL_SetRenderDrawBlendMode(renderer, SDL_BlendMode.SDL_BLENDMODE_BLEND);
        _canvas = SDL_CreateTexture(renderer, SDL_PixelFormat.SDL_PIXELFORMAT_RGBA8888,
            SDL_TextureAccess.SDL_TEXTUREACCESS_TARGET, WIDTH * SUPERSAMPLE, HEIGHT * SUPERSAMPLE);
        if (_canvas != null)
        {
            SDL_SetTextureScaleMode(_canvas, SDL_ScaleMode.SDL_SCALEMODE_LINEAR);
            SDL_SetTextureBlendMode(_canvas, SDL_BlendMode.SDL_BLENDMODE_NONE);
        }
    }

    public (float X, float Y) Pointer(float x, float y) => _layout.Pointer(x, y, Page is Page.Games or Page.Title);

    private void _Resize()
    {
        int w, h;
        var layout = SDL_GetRenderOutputSize(_r, &w, &h) && w > 0 && h > 0
            ? PickerLayout.FromOutput(w, h) : new PickerLayout(WIDTH, HEIGHT);
        if (layout == _layout) return;

        if (!SDL_SetRenderLogicalPresentation(_r, layout.Width, layout.Height,
                SDL_RendererLogicalPresentation.SDL_LOGICAL_PRESENTATION_STRETCH))
            throw new InvalidOperationException(SDL_GetError());

        _layout = layout;
    }

    private void _Viewport(int x, int y, int width = WIDTH)
    {
        var rect = new SDL_Rect { x = x, y = y, w = width, h = HEIGHT };
        SDL_SetRenderViewport(_r, &rect);
    }

    public void LoadPreview(int index, string file)
    {
        if (!File.Exists(file)) return;

        var surface = SDL_LoadBMP(file);
        if (surface == null) return;

        if (_art[index] != null) SDL_DestroyTexture(_art[index]);
        _art[index] = SDL_CreateTextureFromSurface(_r, surface);
        SDL_DestroySurface(surface);
    }

    public void Dispose()
    {
        _PauseMedia(true);
        Array.ForEach(Game.Indices, i =>
        {
            if (_art[i] != null) SDL_DestroyTexture(_art[i]);
        });
        SDL_DestroyTexture(_font);
        if (_canvas == null) return;

        SDL_DestroyTexture(_canvas);
    }

    private void _Box(float x, float y, float w, float h, uint rgb, byte alpha = OPAQUE)
    {
        var rect = new SDL_FRect { x = x, y = y, w = w, h = h };
        SDL_SetRenderDrawColor(_r, BitHelper.Red(rgb), BitHelper.Green(rgb), (byte)rgb, alpha);
        SDL_RenderFillRect(_r, &rect);
    }

    private void _Text(float center, float y, float size, string text, uint color = WHITE,
        float limit = WIDTH - TEXT_MARGIN, Face face = Face.SemiBold, bool alignLeft = false)
    {
        if (text.Length == 0) return;

        int start = (int)face * _metrics.Letters.Length;
        int Glyph(char c)
        {
            int index = _metrics.Letters.IndexOf(c);
            return start + (index >= 0 ? index : _metrics.Letters.IndexOf(MISSING_GLYPH));
        }

        float width = text.Aggregate(EMPTY_WIDTH, (w, c) => w + _metrics.Advance[Glyph(c)]);
        float scale = Math.Min(size / _metrics.Em, limit / width);
        float x = center - (alignLeft ? ORIGIN : width * scale / HALVES) - _metrics.Pad * scale;
        float baseline = y + size * CAP_RATIO + _metrics.Em * scale * BASELINE_RATIO;
        int cell = _metrics.Cell;

        SDL_SetTextureColorMod(_font, BitHelper.Red(color), BitHelper.Green(color), (byte)color);
        Array.ForEach(text.ToCharArray(), c =>
        {
            int i = Glyph(c);
            if (c != SPACE_GLYPH)
            {
                var src = new SDL_FRect { x = i % _metrics.Columns * cell, y = i / _metrics.Columns * cell, w = cell, h = cell };
                var dest = new SDL_FRect { x = x, y = baseline - _metrics.Baseline * scale, w = cell * scale, h = cell * scale };
                SDL_RenderTexture(_r, _font, &src, &dest);
            }

            x += _metrics.Advance[i] * scale;
        });
    }

    private void _Emblem(float x, float y, int index, uint light, uint shade, float size = NATURAL_SCALE)
    {
        void Facet(uint rgb, float ax, float ay, float bx, float by, float cx, float cy)
        {
            var color = _Tint(rgb);
            SDL_Vertex* v = stackalloc SDL_Vertex[TRIANGLE_SIZE];
            v[0] = new() { color = color, position = new() { x = x + ax * size, y = y + ay * size } };
            v[MIDDLE_VERTEX] = new() { color = color, position = new() { x = x + bx * size, y = y + by * size } };
            v[LAST_VERTEX] = new() { color = color, position = new() { x = x + cx * size, y = y + cy * size } };
            SDL_RenderGeometry(_r, null, v, TRIANGLE_SIZE, null, ORIGIN);
        }

        if (index == 0)
        {
            Array.ForEach(RING_SEGMENTS, i =>
            {
                var a = MathF.PI * i / HALF_SEGMENTS;
                var b = a + SWEEP;
                var (s, c) = MathF.SinCos(a);
                var (t, d) = MathF.SinCos(b);
                Facet(light, OUTER_RADIUS*c, OUTER_RADIUS*s, OUTER_RADIUS*d, OUTER_RADIUS*t, INNER_RADIUS*c, INNER_RADIUS*s);
                Facet(shade, INNER_RADIUS*c, INNER_RADIUS*s, OUTER_RADIUS*d, OUTER_RADIUS*t, INNER_RADIUS*d, INNER_RADIUS*t);
            });
            Facet(light, ORIGIN,-CREST_TOP, CREST_WIDTH,CREST_BASE, -CREST_WIDTH,CREST_BASE);
            Facet(shade, ORIGIN,CREST_TIP, CREST_WIDTH,CREST_BASE, -CREST_WIDTH,CREST_BASE);
        }
        else if (index == CRYSTAL_INDEX)
        {
            Facet(light, ORIGIN,-SHARD_PEAK, -SHARD_SPAN,-SHARD_SHOULDER, -SHARD_TIP,OUTER_RADIUS);
            Facet(shade, ORIGIN,-SHARD_PEAK, SHARD_SPAN,-SHARD_SHOULDER, -SHARD_TIP,OUTER_RADIUS);
            Facet(light, -OUTER_RADIUS,-LEFT_PEAK_Y, -FACET_X,-CREST_BASE, -LEFT_ROOT,LEFT_BASE);
            Facet(shade, -OUTER_RADIUS,-LEFT_PEAK_Y, -LEFT_EDGE,LEFT_SHOULDER, -LEFT_ROOT,LEFT_BASE);
            Facet(light, RIGHT_PEAK_X,-RIGHT_PEAK_Y, FACET_X,-RIGHT_TIP, CREST_BASE,RIGHT_ROOT);
            Facet(shade, RIGHT_PEAK_X,-RIGHT_PEAK_Y, RIGHT_EDGE,RIGHT_SHOULDER, CREST_BASE,RIGHT_ROOT);
        }
        else
        {
            Facet(light, -FLAME_TIP_X,-FLAME_TIP_Y, -FLAME_BACK_X,FLAME_BACK_Y, -CREST_BASE,-FLAME_BASE);
            Facet(light, -OUTER_X,-OUTER_Y, -INNER_X,RIGHT_PEAK_Y, -FLAME_BASE,OUTER_RADIUS);
            Facet(light, -LEFT_BASE,INNER_Y, -TRIANGLE_SIZE,-FROST_WIDTH, -FLAME_BASE,OUTER_RADIUS);
            Array.ForEach(ICE_SPIKES, i =>
            {
                var (s, c) = MathF.SinCos(i * MathF.PI / SHARD_TIP);
                Facet(shade, FROST_X,ORIGIN, FROST_X+FROST_BODY*c-FROST_WIDTH*s, FROST_BODY*s+FROST_WIDTH*c, FROST_X+FROST_TIP*c, FROST_TIP*s);
                Facet(light, FROST_X,ORIGIN, FROST_X+FROST_BODY*c+FROST_WIDTH*s, FROST_BODY*s-FROST_WIDTH*c, FROST_X+FROST_TIP*c, FROST_TIP*s);
            });
        }
    }

    private void _Panel(int i, float left, float width, bool focus, bool ready, float expansion)
    {
        var rendered = false;
        bool scenery = Page is Page.Settings or Page.Extras;
        if (ready) _DrawMedia(i, new SDL_FRect { x = left, w = width, h = _layout.Height }, ref rendered, scenery, expansion);
        if (rendered) return;

        var center = left + width / HALVES;
        var bg = ready ? READY_PANEL : EMPTY_PANEL;
        var ink = ready ? _Accent(i) : EMPTY_INK;
        var shade = ready ? PAPER : EMPTY_SHADE;
        _Box(left, ORIGIN, width, _layout.Height, bg);
        var seam = SEAM_TOP + _layout.Top;
        _Plate(left, ORIGIN, width, seam, INK, INK, opacity: UPPER_SHADOW, bottomAlpha: ORIGIN);
        _Plate(left, seam, width, _layout.Height - seam, INK, INK, opacity: ORIGIN, bottomAlpha: LOWER_SHADOW);
        if (scenery || width < MIN_PANEL_WIDTH) return;

        _Viewport(ORIGIN, _layout.Top, _layout.Width);
        _PanelArt(i, center, width, focus, ready, expansion, ink, shade);
        SDL_SetRenderViewport(_r, null);
    }

    private void _PanelArt(int i, float center, float width, bool focus, bool ready, float expansion, uint ink, uint shade)
    {
        if (ready && expansion > 0)
        {
            _ExpandedArt(i, center, width, ink, shade);
            return;
        }

        if (ready && _art[i] != null)
        {
            var art = _art[i];
            var w = Math.Min(width, WIDTH * ACTIVE_FRACTION);
            var h = w * art->h / art->w;
            var dst = new SDL_FRect { x = center - w / HALVES, y = ART_CENTER - h / HALVES, w = w, h = h };
            SDL_RenderTexture(_r, art, null, &dst);
        }
        else _DrawEmblem(center, i, ink, shade);
        _Caption(i, center, width, ready, focus);
    }

    private void _ExpandedArt(int i, float center, float width, uint ink, uint shade)
    {
        if (_art[i] != null)
        {
            float w = Math.Min(width, HEIGHT * _art[i]->w / _art[i]->h);
            float h = w * _art[i]->h / _art[i]->w;
            var image = new SDL_FRect { x = center-w/HALVES, y = (HEIGHT-h)/HALVES, w = w, h = h };
            SDL_RenderTexture(_r, _art[i], null, &image);
        }
        else
        {
            _DrawEmblem(center, i, ink, shade);
            _Text(center, EXPANDED_NAME_TOP, EXPANDED_NAME_SIZE, Game.All[i].Name, WHITE, width - TITLE_MARGIN, Face.BlackItalic);
        }
    }

    private static readonly string[] PLATFORMS = ["Wii U   /   2014", "Nintendo 3DS   /   2014", "Nintendo 3DS   /   2016"];

    private void _Caption(int i, float center, float width, bool ready, bool focus)
    {
        _Text(center, NAME_TOP, focus ? FOCUS_SIZE : IDLE_SIZE, Game.All[i].Name, WHITE, width - TITLE_MARGIN, Face.BlackItalic);
        _Text(center, PLATFORM_TOP, PLATFORM_SIZE, PLATFORMS[i], QUIET);
        _Box(center - HALF_BADGE, BADGE_TOP, BADGE_WIDTH, BADGE_HEIGHT, INK);
        _Text(center, STATUS_TOP, STATUS_SIZE, ready ? READY_LABEL : UNBOUND_LABEL, ready ? _Accent(i) : WHITE, face: Face.ExtraBold);
    }

    private void _DrawEmblem(float center, int i, uint ink, uint shade)
    {
        Array.ForEach(HALOS, iRing =>
        {
            var radius = HALO_RADIUS + HALO_GAP * iRing;
            SDL_SetRenderDrawColor(_r, FULL_CHANNEL, FULL_CHANNEL, FULL_CHANNEL, (byte)(HALO_ALPHA - iRing * HALO_FALLOFF));
            Array.ForEach(HALO_ANGLES, deg =>
            {
                var (sin, cos) = MathF.SinCos(deg * MathF.PI / HALF_CIRCLE);
                var (s, c) = MathF.SinCos((deg + ARC_STEP) * MathF.PI / HALF_CIRCLE);
                SDL_RenderLine(_r, center + radius*cos, EMBLEM_CENTER + radius*sin, center + radius*c, EMBLEM_CENTER + radius*s);
            });
        });
        _Emblem(center, EMBLEM_CENTER, i, ink, shade);
    }

    public void Draw(GameFiles?[] files, int selected, bool controller, string message, string? shot,
        ScreenMode mode = ScreenMode.Single, int scale = DEFAULT_SCALE, GameRenderer renderer = GameRenderer.Default)
    {
        _UpdateMedia(files, selected, shot != null);
        _Resize();
        if (OperatingSystem.IsIOS())
        {
            const byte black = 0;
            SDL_SetRenderDrawColor(_r, black, black, black, OPAQUE);
            SDL_RenderClear(_r);
        }

        bool scaled = _canvas != null && SDL_SetRenderTarget(_r, _canvas);
        if (scaled) SDL_SetRenderScale(_r, (float)_canvas->w / _layout.Width, (float)_canvas->h / _layout.Height);
        var now = SDL_GetTicks();
        var blend = FULL_BLEND - MathF.Exp(-SMOOTH_RATE * (now - _last));
        _last = now;
        _Box(ORIGIN, ORIGIN, _layout.Width, _layout.Height, INK);
        float left = ORIGIN;
        Array.ForEach(Game.Indices, i => left = _DrawTile(files, selected, blend, left, i));
        if (Page == Page.Title)
        {
            if (_TitleReady(selected)) _TitlePrompt(selected, controller);
        }
        else _DrawShell(files, selected, controller, mode, scale, renderer);
        if (message.Length > 0)
        {
            SDL_SetRenderViewport(_r, null);
            _Box(ORIGIN, FOOTER + _layout.FooterOffset - BANNER_HEIGHT, _layout.Width, BANNER_HEIGHT, ERROR_RED, ERROR_ALPHA);
            _Viewport(_layout.Left, _layout.FooterOffset);
            _Text(WIDTH / SUPERSAMPLE, FOOTER - ERROR_OFFSET, ERROR_SIZE, message, ERROR_COLOR);
        }

        SDL_SetRenderViewport(_r, null);
        if (scaled)
        {
            SDL_SetRenderTarget(_r, null);
            SDL_RenderTexture(_r, _canvas, null, null);
        }

        if (shot != null)
        {
            var surface = SDL_RenderReadPixels(_r, null);
            if (surface == null || !SDL_SaveBMP(surface, shot)) throw new IOException(SDL_GetError());

            SDL_DestroySurface(surface);
        }

        SDL_RenderPresent(_r);
    }

    private float _DrawTile(GameFiles?[] files, int selected, float blend, float left, int i)
    {
        var focused = i == selected;
        var target = WIDTH * (focused ? ACTIVE_FRACTION : IDLE_FRACTION);
        if (Page == Page.Title) target = focused ? WIDTH : HIDDEN_WIDTH;
        _widths[i] = float.Lerp(_widths[i], target, blend);
        if (Math.Abs(_widths[i] - target) < SNAP_THRESHOLD) _widths[i] = target;
        var right = left + _widths[i];
        var x = _layout.PanelEdge(left);
        var width = _layout.PanelEdge(right) - x;
        if (width < MIN_WIDTH) return right;

        float expansion = Math.Clamp((_widths[i] - WIDTH * ACTIVE_FRACTION) / (WIDTH * EXPANSION_RANGE), HIDDEN_WIDTH, MIN_WIDTH);
        _Panel(i, x, width, i == selected, files[i] != null, expansion);
        if (i != selected) _Box(x, HIDDEN_WIDTH, width, _layout.Height, HIDDEN_WIDTH, INACTIVE_SHADE);
        return right;
    }

    private static readonly int[] RING_SEGMENTS = Enumerable.Range(0, 12).ToArray();
    private static readonly int[] ICE_SPIKES = Enumerable.Range(-2, 5).ToArray();
    private static readonly int[] HALOS = [0, 1, 2];
    private static readonly int[] HALO_ANGLES = Enumerable.Range(0, 120).Select(i => i * 3).ToArray();

    private void _TitlePrompt(int selected, bool controller)
    {
        _FooterViewport(FADE_HEIGHT, FADE_ALPHA);
        float step = ARROW_TRAVEL * MathF.Sin(SDL_GetTicks() * ARROW_SPEED);
        _Plate(PROMPT_LEFT, PROMPT_TOP, PROMPT_WIDTH, PROMPT_HEIGHT, INK, INK, -PROMPT_LEAN, ORIGIN, PROMPT_ALPHA);
        _Brush(UNDERLINE_LEFT, UNDERLINE_TOP, UNDERLINE_WIDTH, UNDERLINE_HEIGHT, _Accent(selected));
        _Text(CENTER_X, PROMPT_TEXT_TOP, PROMPT_SIZE, PRESS_START, WHITE, PROMPT_LIMIT, Face.BlackItalic);
        _Chevron(LEFT_ARROW+step, ARROW_Y, ADVANCE, _Accent(selected));
        _Chevron(RIGHT_ARROW-step, ARROW_Y, -ADVANCE, _Accent(selected));
        _Keycap(BACK_KEY_X, KEY_Y, _KeyLabel(controller, BACK_BUTTON, ESCAPE_KEY));
        _Text(BACK_X, HINT_TOP, HINT_SIZE, BACK_LABEL);
        _Keycap(START_KEY_X, KEY_Y, _KeyLabel(controller, START_BUTTON, ENTER_KEY), _Accent(selected));
        _Text(START_X, HINT_TOP, HINT_SIZE, START_LABEL);
    }

    public void Loading(int selected, bool titleLoaded)
    {
        _AdvanceTitle(selected);
        _Resize();
        _Panel(selected, ORIGIN, _layout.Width, true, true, EXPANDED);
        _FooterViewport(FADE_HEIGHT, LOADING_FADE_ALPHA);
        _Text(CENTER_X, LOADING_TOP, LOADING_SIZE, titleLoaded ? OPENING_LABEL : LOADING_LABEL, WHITE, LOADING_LIMIT, Face.BlackItalic);
        _Box(BAR_LEFT, BAR_TOP, BAR_WIDTH, BAR_HEIGHT, INK);
        var offset = TRAVEL - TRAVEL * MathF.Cos(SDL_GetTicks() * SPEED);
        _Box(BAR_LEFT + offset, BAR_TOP, MARKER_WIDTH, BAR_HEIGHT, _Accent(selected));
        if (!MobileHost.Active)
        {
            _Keycap(BACK_KEY_X, KEY_Y, ESCAPE_KEY);
            _Text(CANCEL_X, HINT_TOP, HINT_SIZE, CANCEL_LABEL);
        }

        SDL_SetRenderViewport(_r, null);
        SDL_RenderPresent(_r);
    }

    private string _ActionCaption(bool ready)
    {
        if (Page == Page.Settings) return CONFIRM_LABEL;

        if (ready) return PLAY_LABEL;

        return MobileHost.Active ? IMPORT_LABEL : CHOOSE_ROM_LABEL;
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
        if (Page == Page.Games) Prompt(TAB_KEY, _KeyLabel(controller, SETTINGS_BUTTON, FOOTER_BAR_TAB_KEY), TAB_LABEL, SETTINGS_LABEL);
        if (Page == Page.Settings && _row != _RowCount(selected) - 1) Prompt(CHANGE_KEY, ADJUST_KEYS, FOOTER_BAR_CHANGE_LABEL, ADJUST_LABEL);
        if (Page != Page.Games) Prompt(GAME_KEY, _KeyLabel(controller, CYCLE_BUTTON, FOOTER_BAR_GAME_KEY), GAME_LABEL, FOOTER_BAR_GAME_LABEL);
        if (Page != Page.Extras) Prompt(CONFIRM_KEY, _KeyLabel(controller, START_BUTTON, ENTER_KEY), FOOTER_BAR_CONFIRM_LABEL, _ActionCaption(ready), true);
        if (Page == Page.Games && MobileHost.Ios) return;

        Prompt(BACK_KEY, _KeyLabel(controller, BACK_BUTTON, ESCAPE_KEY), FOOTER_BAR_BACK_LABEL, Page == Page.Games ? QUIT_LABEL : BACK_LABEL);
    }
}
