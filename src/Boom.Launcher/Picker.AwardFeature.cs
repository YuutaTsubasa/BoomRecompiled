using Boom.Titles;
using SDL;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private const int FEATURE_X = AWARD_LEFT + 216, FEATURE_W = AWARD_END - FEATURE_X - 20;
    private const int FEATURE_GAP = 7, FEATURE_BOTTOM = FEATURE_HEIGHT - FEATURE_GAP;
    private const int PAGE_CUT = -23, PAGE_LEFT = FEATURE_X - 10, PAGE_TAIL = AWARD_LEFT + 157;
    private const int BALLOON_TOP = 76, BALLOON_TIP = 102, BALLOON_LOW = 114, BALLOON_RIGHT = PAGE_LEFT + 18;
    private const int VOICE_TOP = 11, VOICE_H = 27, VOICE_MARGIN = 20, VOICE_SIZE = 17, VOICE_W = 150;
    private const int VOICE_MIN = 52, VOICE_GAP = 12, VOICE_SHIFT = 5, NUM_SHIFT = 4;
    private const int STATUS_W = 103, STATUS_X = AWARD_END - 66, META_TOP = 15;
    private const int QUOTE_SIZE = 31, QUOTE_Y = 42, BIG_LINE = 35, SINGLE_Y = 54, LINE_H = 31;
    private const int TASK_Y = 112, TASK_SIZE = 18, TASK_LINE = 21, SIMPLE_Y = 119;
    private const int DETAIL_Y = 144, DETAIL_SIZE = 16, ITEM_LEFT = AWARD_LEFT + 11, NUM_Y = 6, NUM_H = 23;
    private const uint STATUS_TEXT = 0x126044, META_INK = 0x49515d, QUOTE_INK = 0x102034, SHEET = 0xfff9e6;
    private const uint STATUS_GREEN = 0xb9f1ca, STATUS_GREY = 0xe2dfd6;
    private const uint CRYSTAL_PAPER = 0xf0faff, CRYSTAL_INK = 0x172657, CRYSTAL_LOCK = 0xd8e4fa;
    private bool _fireMenu => Extras?.Fire == true;
    private bool _crystalMenu => Extras?.Crystal == true;
    private const string REWARD_PREFIX = "REWARD   /   ";
    private const char SPACE = ' ';
    private const float FIT_RATIO = 1.07f, TYPE_INK = .84f, TYPE_OFFSET = .17f;

    private TitleScene.LyricHeadings? _awardHeadings;

    private void _ReleaseAwardHeadings()
    {
        _awardHeadings?.Dispose();
        _awardHeadings = null;
    }

    private void _PrepareAwardHeadings(GameFiles? files, ExtraPages page, bool wait)
    {
        if (_awardHeadings?.Source != files)
        {
            _ReleaseAwardHeadings();
            if (files == null) return;

            var items = page.Catalog;
            _awardHeadings = new(files, [AWARD_LOCKED, AWARD_EARNED,
                .. items.Select(a => a.Speaker.ToUpperInvariant()), .. items.Select(a => a.Category),
                .. items.Select(a => string.Format(AWARD_ID, a.Id)),
                .. items.Select(a => a.Title),
                .. items.SelectMany(a => _BadgeLines(a.Title, QUOTE_SIZE, Face.BlackItalic))], handheld: page.Handheld);
        }

        _awardHeadings?.Update(_r, wait);
    }

    private float _AwardScale(string text, int size, float limit)
    {
        if (_awardHeadings?.Measure(text) is not { } bounds) return ORIGIN;

        return Math.Min(limit / bounds.Width, size * TYPE_INK / bounds.Height);
    }

    private static float _AwardTextTop(int top, int height, int size) =>
        top + MathF.Ceiling((height - size * TYPE_INK) * CENTER) - size * TYPE_OFFSET;

    private void _AwardHeading(float x, float y, int size, string text, uint color, float limit,
        float? shared = null, bool centered = false)
    {
        var scale = shared ?? _AwardScale(text, size, limit);
        if (scale > ORIGIN && _awardHeadings?.Measure(text) is { } bounds)
        {
            var width = bounds.Width * scale;
            var area = new SDL_FRect
            {
                x = centered ? x - width * CENTER : x, y = y + size * TYPE_OFFSET,
                w = width, h = size * TYPE_INK
            };
            if (_awardHeadings.Draw(_r, text, area, BitHelper.Red(color), BitHelper.Green(color), (byte)color)) return;
        }

        _Text(x, y, size, text, color, limit, Face.BlackItalic, !centered);
    }

    private void _Feature(Achievement item, int y, bool earned, string progress)
    {
        var paint = _Paint(item.Speaker);
        uint paper = _AwardColor(SHEET, CRYSTAL_PAPER, FROST_PAPER);
        _Splash(AWARD_LEFT, y, paint, item, earned);
        _Plate(PAGE_LEFT, y, AWARD_END - PAGE_LEFT, FEATURE_HEIGHT, paper, _AwardColor(PAPER, CRYSTAL_PAPER, FROST_TEXT), PAGE_CUT);
        _Box(PAGE_LEFT, y, AWARD_END - PAGE_LEFT, FEATURE_HEIGHT, paper);
        _Triangle(paper, BALLOON_RIGHT, y + BALLOON_TOP, PAGE_TAIL, y + BALLOON_TIP, BALLOON_RIGHT, y + BALLOON_LOW);
        _Box(AWARD_LEFT, y + FEATURE_BOTTOM, AWARD_WIDTH, FEATURE_GAP, earned ? _awardStripe : PIN_STEEL);
        _Brush(ITEM_LEFT, y + NUM_Y, AWARD_NUM_W, NUM_H, PIN_INK);
        float numberTop = _AwardTextTop(y + NUM_Y, NUM_H, GROUP_SIZE);
        _AwardHeading(ITEM_LEFT + AWARD_NUM_W / HALVES - NUM_SHIFT, numberTop, GROUP_SIZE,
            string.Format(AWARD_ID, item.Id), WHITE, AWARD_NUM_W, centered: true);

        _Byline(item, paint, y, earned);
        _Headline(item.Title, y);
        var detail = Extras?.Handheld == true ? progress : item.Id switch
        {
            LyricAchievement.STORY => REWARD_PREFIX + MovementReward.HUB.Label,
            LyricAchievement.COMPLETE => REWARD_PREFIX + MovementReward.STAGE.Label,
            _ => progress
        };
        _Condition(item.Task, y, detail, paint.Shadow);
    }

    private void _Byline(Achievement item, Paint paint, int y, bool earned)
    {
        var speaker = item.Speaker.ToUpperInvariant();
        float ink = _awardHeadings?.Measure(speaker) is { } bounds
            ? bounds.Width * VOICE_SIZE * TYPE_INK / bounds.Height
            : _TextWidth(speaker, Face.BlackItalic) * VOICE_SIZE / _metrics.Em;
        float width = Math.Clamp(VOICE_MARGIN + ink, VOICE_MIN, VOICE_W);
        _Brush(FEATURE_X, y + VOICE_TOP, width, VOICE_H, paint.Shadow);
        _AwardHeading(FEATURE_X + width * CENTER - VOICE_SHIFT, y + META_TOP, VOICE_SIZE, speaker, WHITE,
            width - VOICE_GAP, centered: true);
        float source = FEATURE_X + width + VOICE_GAP;
        _Text(source, y + META_TOP, GROUP_SIZE, item.Scene, META_INK,
            STATUS_X - STATUS_W * CENTER - VOICE_GAP - source, Face.ExtraBold, true);
        var locked = _AwardColor(STATUS_GREY, CRYSTAL_LOCK, FROST_TEXT);
        var unlocked = _fireMenu ? FIRE_GOLD : STATUS_GREEN;
        var background = earned ? unlocked : locked;
        var label = earned ? STATUS_TEXT : META_INK;
        _Plate(STATUS_X - STATUS_W * CENTER, y + VOICE_TOP, STATUS_W, VOICE_H, background, background, AWARD_TILT);
        _AwardHeading(STATUS_X + AWARD_TILT * CENTER, y + META_TOP, GROUP_SIZE, earned ? AWARD_EARNED : AWARD_LOCKED,
            _fireMenu ? FROST_INK : label, STATUS_W - VOICE_GAP, centered: true);
    }

    private string[] _BadgeLines(string text, int size, Face face)
    {
        bool fits = face != Face.BlackItalic || text.Length <= TitleScene.LyricHeadings.MAX_LETTERS;
        if (fits && _TextWidth(text, face) * size / _metrics.Em <= FEATURE_W * FIT_RATIO) return [text];

        int cut = Enumerable.Range(STEP, text.Length - STEP)
            .Where(i => text[i] == SPACE).DefaultIfEmpty().MinBy(i => Math.Abs(i - text.Length / HALVES));
        return cut == ORIGIN ? [text] : [text[..cut], text[(cut + STEP)..]];
    }

    private void _Headline(string title, int y)
    {
        var lines = _BadgeLines(title, QUOTE_SIZE, Face.BlackItalic);
        bool single = lines.Length == STEP;
        int size = single ? BIG_LINE : QUOTE_SIZE;
        float scale = lines.Min(text => _AwardScale(text, size, FEATURE_W));
        int line = y + (single ? SINGLE_Y : QUOTE_Y);
        Array.ForEach(lines, text =>
        {
            _AwardHeading(FEATURE_X, line, size, text, _AwardColor(QUOTE_INK, CRYSTAL_INK, FROST_INK), FEATURE_W, scale);
            line += LINE_H;
        });
    }

    private void _Condition(string task, int y, string detail, uint color)
    {
        if (detail.Length != ORIGIN)
        {
            _Text(FEATURE_X, y + TASK_Y, TASK_SIZE, task, INK, FEATURE_W, Face.ExtraBold, true);
            _Text(FEATURE_X, y + DETAIL_Y, DETAIL_SIZE, detail, color, FEATURE_W, Face.ExtraBold, true);
            return;
        }

        var lines = _BadgeLines(task, TASK_SIZE, Face.ExtraBold);
        int line = y + (lines.Length == STEP ? SIMPLE_Y : TASK_Y);
        Array.ForEach(lines, text =>
        {
            _Text(FEATURE_X, line, TASK_SIZE, text, META_INK, FEATURE_W, Face.ExtraBold, true);
            line += TASK_LINE;
        });
    }
}
