using System.Text.Json;
using Boom.Titles;
using SDL;
using static SDL.SDL3;
using Headings = Boom.Titles.TitleScene.LyricHeadings;

namespace Boom.Launcher;

internal sealed class NoticeSource(string? image, string? discKey = null, string? commonKey = null) : ITitleSource
{
    public string Image => image ?? string.Empty;
    public string? DiscKey => discKey;
    public string? CommonKey => commonKey;
}

internal sealed unsafe class AchievementNotice(Achievement[] catalog, string fontRoot, Func<int[]> poll,
    Action<string> log, AwardTheme theme, NoticeSource source, Task<UnlockSound?> sound) : IDisposable
{
    private const int MARGIN = 18, STEP = 1, ORIGIN = 0;
    private const float SCALE = .6f;
    private const int SAMPLES = 2;
    private const long DURATION = 3900;
    private const string ERROR = "[achievement] Notification unavailable: ";
    private const string SOUND_ERROR = "[achievement] Sound unavailable: ";
    private static volatile UnlockSound? _playing;
    internal static UnlockSound? Sound => _playing;

    internal static UnlockSound? LoadSound(Func<UnlockSound> load, Action<string> report)
    {
        try { return load(); }
        catch (Exception error)
        {
            report(SOUND_ERROR + error.Message);
            return null;
        }
    }

    private readonly Queue<int> _queue = new();
    private readonly Headings.Font _font = new(source, theme != AwardTheme.Lyric);
    private TitleScene.AwardPictures? _pictures;
    private NoticeCaption? _pending;
    private SDL_Window* _popup;
    private long _until;

    internal void Update(SDL_Window* parent, bool waiting, bool headless, bool foreground)
    {
        if (waiting) return;

        var added = poll();
        if (headless) return;

        Array.ForEach(added, _queue.Enqueue);
        var now = Environment.TickCount64;
        var visible = !GameOverlay.InSettings && (MenuStartup.Embedded ? foreground : SDL_GetKeyboardFocus() == parent);
        if (_popup != null && (!visible || now >= _until)) _Close();
        if (!visible || _popup != null) return;

        if (_pending == null && _queue.TryDequeue(out int id))
        {
            _pictures ??= new(source, theme != AwardTheme.Lyric, theme == AwardTheme.Fire);
            _pending = new(catalog[id - STEP], _font);
        }

        if (_pending is not { Type.Ready: true } caption || _pictures is not { Ready: true } pictures || !sound.IsCompleted) return;

        _pending = null;
        _Show(parent, caption, pictures);
    }

    private void _Show(SDL_Window* parent, NoticeCaption caption, TitleScene.AwardPictures pictures)
    {
        try
        {
            if (_Open(parent, caption, pictures))
            {
                if (!GameOverlay.Muted && sound.IsCompletedSuccessfully && sound.Result is { } clip)
                {
                    clip.Play();
                    _playing = clip;
                }

                _until = Environment.TickCount64 + DURATION;
                return;
            }

            log(ERROR + SDL_GetError());
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            log(ERROR + error.Message);
        }

        _Close();
    }

    private bool _Open(SDL_Window* parent, NoticeCaption caption, TitleScene.AwardPictures pictures)
    {
        int width, height;
        if (!SDL_GetWindowSize(parent, &width, &height)) return false;

        float scale = Math.Min(SCALE, Math.Min(width / (float)NoticeCard.WIDTH, height / (float)NoticeCard.HEIGHT));
        int w = (int)(NoticeCard.WIDTH * scale), h = (int)(NoticeCard.HEIGHT * scale);
        int x = Math.Max(ORIGIN, width - w - MARGIN), y = Math.Max(ORIGIN, height - h - MARGIN);
        _popup = SDL_CreatePopupWindow(parent, x, y, w, h, SDL_WindowFlags.SDL_WINDOW_TOOLTIP);
        if (_popup == null) return false;

        var surface = SDL_GetWindowSurface(_popup);
        if (surface == null) return false;

        var card = SDL_CreateSurface(surface->w * SAMPLES, surface->h * SAMPLES, SDL_PixelFormat.SDL_PIXELFORMAT_ARGB8888);
        if (card == null) return false;

        try
        {
            var renderer = SDL_CreateSoftwareRenderer(card);
            if (renderer == null) return false;

            try
            {
                SDL_SetRenderScale(renderer, card->w / (float)NoticeCard.WIDTH, card->h / (float)NoticeCard.HEIGHT);
                var root = Environment.GetEnvironmentVariable(fontRoot) ?? AppContext.BaseDirectory;
                using var pins = new TitleScene.AwardPictures.Pins(pictures);
                var notice = new NoticeCard(renderer, theme, caption) { Pictures = pins };
                if (!notice.Draw(root)) return false;
            }
            finally
            {
                caption.Type.Dispose();
                SDL_DestroyRenderer(renderer);
            }

            return SDL_BlitSurfaceScaled(card, null, surface, null, SDL_ScaleMode.SDL_SCALEMODE_LINEAR)
                && SDL_UpdateWindowSurface(_popup);
        }
        finally { SDL_DestroySurface(card); }
    }

    private void _Close()
    {
        if (_popup == null) return;

        var clip = _playing;
        _playing = null;
        clip?.Stop();
        SDL_DestroyWindow(_popup);
        _popup = null;
    }

    public void Dispose()
    {
        _pending?.Type.Dispose();
        _pending = null;
        _Close();
    }
}
