using Boom.Titles.Assets;
using Boom.Titles.Display;
using SDL;
using static SDL.SDL3;

namespace Boom.Titles;

public sealed unsafe partial class TitleScene
{
    private struct InkBounds(SurfaceMap art) : IPixelVisitor
    {
        private const int ALPHA = 3, THRESHOLD = 8;
        private int _left = art.Width, _top = art.Height, _right, _bottom;
        public readonly SDL_FRect Area => new() { x = _left, y = _top, w = _right - _left, h = _bottom - _top };

        public void Visit(int index)
        {
            if (art.Rgba[index * BYTES_PER_PIXEL + ALPHA] <= THRESHOLD) return;

            var x = index % art.Width;
            var y = index / art.Width;
            _left = Math.Min(_left, x);
            _top = Math.Min(_top, y);
            _right = Math.Max(_right, x + 1);
            _bottom = Math.Max(_bottom, y + 1);
        }
    }

    private const int SUBTITLE_TOP = 266;
    private static readonly Letter[] LETTERS = _ReadLayout();
    private static readonly Letter[] LYRIC_SUBTITLE = LETTERS.Where(l => l.Target.Y >= SUBTITLE_TOP).ToArray();
    private static readonly int LYRIC_LEFT = LYRIC_SUBTITLE.Min(l => l.Target.X);
    private static readonly int LYRIC_WIDTH = LYRIC_SUBTITLE.Max(l => l.Target.X + l.Target.W) - LYRIC_LEFT;
    private static readonly int LYRIC_HEIGHT = LYRIC_SUBTITLE.Max(l => l.Target.Y + l.Target.H) - SUBTITLE_TOP;
    private SurfaceMap? _iconImage;
    private SDL_Texture* _icon;
    private SDL_Texture* _subtitle;
    private SDL_FRect _bounds;

    private void _PrepareBadges(SDL_Renderer* renderer)
    {
        if (_iconImage != null) _icon = _OptionalTexture(renderer, _iconImage);

        _iconImage = null;
        if (_scene?.Subtitle is not { } art) return;

        var ink = new InkBounds(art);
        PixelTraversal.Apply(ref ink, FIRST_FRAME, art.Width * art.Height);
        _bounds = ink.Area;
        if (_bounds.w <= 0) return;

        _subtitle = _OptionalTexture(renderer, art);
    }

    private static SDL_Texture* _OptionalTexture(SDL_Renderer* renderer, SurfaceMap image)
    {
        try { return FilteredLayer.Create(renderer, image); }
        catch (IOException) { return null; }
    }

    public bool DrawIcon(SDL_Renderer* renderer, SDL_FRect area) =>
        Ready && _icon != null && SDL_RenderTexture(renderer, _icon, null, &area);

    public bool DrawSubtitle(SDL_Renderer* renderer, SDL_FRect area, bool centered)
    {
        if (!Ready || (_page == null && _subtitle == null)) return false;

        var width = _page == null ? _bounds.w : LYRIC_WIDTH;
        var height = _page == null ? _bounds.h : LYRIC_HEIGHT;
        var scale = Math.Min(area.w / width, area.h / height);
        var x = centered ? area.x + (area.w - width * scale) / HALVES : area.x;
        var y = area.y + (area.h - height * scale) / HALVES;
        if (_page == null)
        {
            var src = _bounds;
            var dst = new SDL_FRect { x = x, y = y, w = width * scale, h = height * scale };
            return SDL_RenderTexture(renderer, _subtitle, &src, &dst);
        }

        _DrawLetters(renderer, LYRIC_SUBTITLE, x - LYRIC_LEFT * scale, y - SUBTITLE_TOP * scale, scale);
        return true;
    }

    private void _ReleaseBadges()
    {
        _iconImage = null;
        if (_icon != null) SDL_DestroyTexture(_icon);
        if (_subtitle != null) SDL_DestroyTexture(_subtitle);
        _icon = _subtitle = null;
    }
}
