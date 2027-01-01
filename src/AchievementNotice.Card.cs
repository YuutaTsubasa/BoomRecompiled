using System.Text.Json;
using SDL;
using static SDL.SDL3;
using Headings = Boom.Titles.TitleScene.LyricHeadings;

namespace Boom.Launcher;

internal sealed class NoticeCaption
{
    internal Achievement Item { get; }
    internal string[] Lines { get; }
    internal string Speaker { get; }
    internal string Number { get; }
    internal Headings Type { get; }

    internal NoticeCaption(Achievement item, Headings.Font font)
    {
        Item = item;
        Speaker = item.Speaker.ToUpperInvariant();
        Number = string.Format(AwardCanvas.AWARD_ID, item.Id);
        Lines = Achievement.SplitLines(item.Title);
        Type = new(font, [item.Title, .. Lines, Speaker, Number, item.Category, AwardCanvas.AWARD_EARNED]);
    }
}

internal sealed unsafe class NoticeCard(SDL_Renderer* renderer, AwardTheme theme, NoticeCaption caption) : AwardCanvas(renderer)
{
    internal const int WIDTH = 840, HEIGHT = 180;
    private const int BODY = 204, LEFT = 222, RIGHT = WIDTH - 20, LINE = RIGHT - LEFT;
    private const int BASE = 172, CUT = -21, TIP = 168, TIP_TOP = 74, TIP_MID = 104, TIP_LOW = 116;
    private const int HEADER = 34, BAND = 38, TOP = HEADER - BAND / HALVES;
    private const int LABEL = 21, GAP = 16, PAD = 32, MAX_TAG = 202, MIN_TAG = 76, LEAN = -6;
    private const int TAG_END = RIGHT - 182, TICK_START = TAG_END + 10, TICK_MID = TICK_START + 8;
    private const int TICK_END = TICK_MID + 14, TICK_DROP = 8, TICK_RISE = 7, WEIGHT = 5;
    private const int NUMBER_X = 13, NUMBER_Y = 5, NUMBER_W = 55, NUMBER_H = 29, NUMBER_SIZE = 17;
    private const int MID = 112, BREAK = 24, BIG = 40, NORMAL = 35, MIN_SINGLE = 31;
    private const float EM_RATIO = .72f, FALLBACK_TOP = .59f;
    private const int HEADER_INSET = 12, TICK_GAP = 9;
    private const string FOLDER = "Fonts", IMAGE = "UiFont.png", DATA = "UiFont.json";
    private SDL_Texture* _fallback;
    private UiMetrics _metrics;
    protected override AwardTheme Theme => theme;

    internal bool Draw(string root)
    {
        caption.Type.Update(_r, true);
        if (!_HasType() && !_Fallback(root)) return false;

        SDL_SetRenderDrawBlendMode(_r, SDL_BlendMode.SDL_BLENDMODE_BLEND);
        var item = caption.Item;
        var paint = _Paint(item.Speaker);
        _Splash(ORIGIN, ORIGIN, paint, item, true);
        _Plate(BODY, ORIGIN, WIDTH, HEIGHT, _paper, _paper, CUT);
        _Triangle(_paper, BODY, TIP_TOP, TIP, TIP_MID, BODY, TIP_LOW);
        _Box(ORIGIN, BASE, WIDTH, HEIGHT - BASE, _awardStripe);
        _Brush(NUMBER_X, NUMBER_Y, NUMBER_W, NUMBER_H, PIN_INK);
        _Label(caption.Number, NUMBER_X + LEAN * CENTER, NUMBER_Y + NUMBER_H * CENTER, NUMBER_W - HEADER_INSET / HALVES, NUMBER_SIZE, WHITE, true);
        _Header(paint.Shadow);
        _Title();
        return SDL_RenderPresent(_r);
    }

    private bool _HasType() => caption.Type.Measure(caption.Speaker) != null && caption.Type.Measure(caption.Number) != null
        && caption.Type.Measure(caption.Item.Category) != null && caption.Type.Measure(AWARD_EARNED) != null
        && caption.Lines.All(line => caption.Type.Measure(line) != null);

    private bool _Fallback(string root)
    {
        var dir = Path.Combine(root, FOLDER);
        _metrics = JsonSerializer.Deserialize<UiMetrics>(File.ReadAllText(Path.Combine(dir, DATA)));
        var image = SDL_LoadPNG(Path.Combine(dir, IMAGE));
        if (image == null) return false;

        _fallback = SDL_CreateTextureFromSurface(_r, image);
        SDL_DestroySurface(image);
        return _fallback != null;
    }

    private void _Header(uint color)
    {
        float tag = Math.Clamp(_Ratio(caption.Speaker) * LABEL + PAD, MIN_TAG, MAX_TAG);
        _Brush(LEFT, TOP, tag, BAND, color);
        _Label(caption.Speaker, LEFT + LEAN + HEADER_INSET, HEADER, tag - HEADER_INSET * HALVES, LABEL, WHITE, true);
        float column = LEFT + tag + GAP;
        _Label(caption.Item.Category, column, HEADER, TAG_END - column - GAP, LABEL, _titleInk);
        var fill = _fireMenu ? FIRE_GOLD : _awardStripe;
        _Plate(TAG_END, TOP, RIGHT - TAG_END, BAND, fill, fill, LEAN);
        _Stroke(TICK_START, HEADER, TICK_MID, HEADER + TICK_DROP, WEIGHT, _titleInk);
        _Stroke(TICK_MID, HEADER + TICK_DROP, TICK_END, HEADER - TICK_RISE, WEIGHT, _titleInk);
        _Label(AWARD_EARNED, TICK_END + TICK_GAP, HEADER, RIGHT - TICK_END - TICK_GAP - HEADER_INSET, LABEL, _titleInk, true);
    }

    private float _Ratio(string text)
    {
        if (_fallback == null && caption.Type.Measure(text) is { } bounds) return bounds.Width / bounds.Height;

        return _metrics.Width(text, Face.BlackItalic) / (_metrics.Em * EM_RATIO);
    }

    private void _Title()
    {
        string title = caption.Item.Title;
        if (caption.Lines.Length == STEP ||
            (_fallback != null || caption.Type.Measure(title) != null) && _Ratio(title) * MIN_SINGLE <= LINE)
        {
            _Label(title, LEFT, MID, LINE, BIG, _titleInk);
            return;
        }

        float Height(string text)
        {
            if (_fallback != null || caption.Type.Measure(text) is not { } bounds) return NORMAL;

            bool compact = Theme == AwardTheme.Lyric && text.Length > Headings.MAX_LETTERS;
            return compact ? bounds.Height * HALVES : bounds.Height;
        }

        float scale = caption.Lines.Min(line => Math.Min(NORMAL, LINE / _Ratio(line)) / Height(line));
        void Line(int index, int y)
        {
            string text = caption.Lines[index];
            _Label(text, LEFT, y, LINE, Height(text) * scale, _titleInk);
        }

        Line(ORIGIN, MID - BREAK);
        Line(STEP, MID + BREAK);
    }

    private void _Label(string text, float left, float middle, float limit, float size, uint color, bool center = false)
    {
        var red = BitHelper.Red(color);
        var green = BitHelper.Green(color);
        float width = Math.Min(_Ratio(text) * size, limit);
        float x = center ? left + (limit - width) * CENTER : left;
        if (_fallback != null)
        {
            SDL_SetTextureColorMod(_fallback, red, green, (byte)color);
            float em = width / (_metrics.Width(text, Face.BlackItalic) / _metrics.Em);
            _metrics.Draw(_r, _fallback, x, middle - em * FALLBACK_TOP, em, text, limit, Face.BlackItalic, true);
            return;
        }

        SDL_FRect area = new() { x = x, y = middle - size * CENTER, w = width, h = size };
        caption.Type.Draw(_r, text, area, red, green, (byte)color);
    }
}
