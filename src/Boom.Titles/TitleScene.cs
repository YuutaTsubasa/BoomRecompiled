using System.Diagnostics;
using System.Text.Json;
using Boom.Formats.Wiiu;
using Boom.Titles.Assets;
using Boom.Titles.Display;
using SDL;
using static SDL.SDL3;

namespace Boom.Titles;

public sealed unsafe partial class TitleScene(ITitleSource files, Func<ITitleSource, ProcessStartInfo>? startWorker = null) : IDisposable
{
    private readonly record struct Region(int X, int Y, int W, int H);
    private readonly record struct Letter(string Atlas, Region Source, Region Target);
    private const int HALVES = 2;
    private const float CRYSTAL_RATIO = 1.28f, DEFAULT_RATIO = .92f, MAX_RATIO = .94f, COMPACT_RATIO = .82f;
    private const float ICE_TOP = .18f, LYRIC_TOP = .20f, DEFAULT_INSET = .33f, LYRIC_INSET = .36f;
    private const float CRYSTAL_TOP = .07f;
    private const int ATLAS_WIDTH = 660;
    private const string SECONDARY_ATLAS = "i5", LAYOUT_RESOURCE = "LyricTitleLayout.json";
    private const string WORLD_MAP = "/Levels/WorldMap/Frontend/All_Combined.asan.cooked";
    private const string BOOT_IMAGE = "/meta/bootTvTex.tga";
    private const int FIRST_FRAME = 0, BYTES_PER_PIXEL = 4;
    private const double SECONDS = 1.0, MAX_BACKLOG = .25;
    private const int WORKER_TIMEOUT = 30;
    private const float HANDHELD_FPS = PoseClip.FRAME_RATE;
    private const double CAMERA_SPEED = 1.5;

    private static Letter[] _ReadLayout()
    {
        using var stream = typeof(TitleScene).Assembly.GetManifestResourceStream(LAYOUT_RESOURCE)!;
        return JsonSerializer.Deserialize<Letter[]>(stream, JsonSerializerOptions.Web)!;
    }

    public static bool IsWiiU(ITitleSource source) =>
        !string.IsNullOrEmpty(source.DiscKey) || WiiUContent.IsUnpacked(source.Image);

    private readonly bool _wiiU = IsWiiU(files);
    public ITitleSource Files => files;
    private bool ArtworkOnly { get; init; }
    public static TitleScene ForArtwork(ITitleSource files) => new(files) { ArtworkOnly = true };
    public bool Ready => _title != null;
    public bool Still => _wiiU && startWorker == null;
    public TitleTheme? Music => _background == null ? null : _movie?.Music;
    private readonly CancellationTokenSource _stop = new();
    private readonly Stopwatch _clock = new();
    private HandheldTitleScene? _scene;
    private MovieStreams? _movie;
    private SurfaceMap? _frame, _logo, _secondPage;
    private SDL_Texture* _background, _title, _page;
    private Task? _next, _lyricArt;
    private double _due;
    public string? Error { get; private set; }

    private void _DecodeLyricArt()
    {
        using var disc = GameDisc.Open(files);
        _iconImage = disc.ReadIcon();
        (_logo, _secondPage) = TitleArtwork.Lyric(disc);
        if (!Still || ArtworkOnly) return;

        _frame = TitleArtwork.BootImage(disc.Find(BOOT_IMAGE));
    }

    private bool _PrepareLyricArt(SDL_Renderer* renderer, bool wait)
    {
        _lyricArt ??= Task.Run(_DecodeLyricArt);
        _next ??= Still ? _lyricArt : Task.Run(() => _Decode(FIRST_FRAME));
        if (!wait && !_lyricArt.IsCompleted) return false;

        _lyricArt.GetAwaiter().GetResult();
        _lyricArt = null;
        _PrepareArtwork(renderer);
        return !ArtworkOnly;
    }

    private void _Decode(double time)
    {
        if (_wiiU)
        {
            _stop.CancelAfter(TimeSpan.FromSeconds(WORKER_TIMEOUT));
            if (_movie == null) _movie = new(startWorker!(files), _stop.Token);
            else _movie.Frame();
            _stop.CancelAfter(Timeout.Infinite);
            return;
        }

        if (_scene == null)
        {
            using var disc = GameDisc.Open(files);
            _iconImage = disc.ReadIcon();
            _scene = new(disc, disc.Assets.Any(a => a.Path == WORLD_MAP));
        }

        _frame = _scene.Frame(time, time * CAMERA_SPEED);
        _logo = _scene.Logo.At(time);
    }

    public void Update(SDL_Renderer* renderer, bool wait)
    {
        if (_disposed || (Still || ArtworkOnly) && Ready) return;

        try
        {
            if (_wiiU && !Ready && !_PrepareLyricArt(renderer, wait)) return;

            _next ??= Task.Run(() => _Decode(FIRST_FRAME));
            if (!wait && (!_next.IsCompleted || _clock.Elapsed.TotalSeconds < _due)) return;

            var frame = _next;
            _next = null;
            frame.GetAwaiter().GetResult();
            _PrepareTextures(renderer);

            if (_movie != null) MovieTexture.Update(_background, _movie);
            else
            {
                fixed (byte* pixels = _frame!.Rgba)
                    if (!SDL_UpdateTexture(_background, null, (nint)pixels, _frame.Width * BYTES_PER_PIXEL))
                        throw new IOException(SDL_GetError());
            }

            if (Still) return;

            _QueueFrame();
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            Console.Error.WriteLine("Title preview: " + Error);
            Dispose();
        }
    }

    private void _QueueFrame()
    {
        var now = _clock.Elapsed.TotalSeconds;
        if (_movie == null) _due = Math.Max(now, _due + SECONDS / HANDHELD_FPS);
        else if (_clock.IsRunning) _due = Math.Max(now - MAX_BACKLOG, _due + _movie.FrameSeconds);

        var time = _due;
        _next = Task.Run(() => _Decode(time));
    }

    private void _PrepareArtwork(SDL_Renderer* renderer)
    {
        _title = FilteredLayer.Create(renderer, _logo!);
        _PrepareBadges(renderer);
        if (_secondPage == null) return;

        _page = FilteredLayer.Create(renderer, _secondPage);
    }

    private void _PrepareTextures(SDL_Renderer* renderer)
    {
        if (_background == null)
        {
            if (!Ready) _PrepareArtwork(renderer);

            _background = _movie != null ? MovieTexture.Create(renderer, _movie)
                : SDL_CreateTexture(renderer, SDL_PixelFormat.SDL_PIXELFORMAT_ABGR8888,
                    SDL_TextureAccess.SDL_TEXTUREACCESS_STREAMING, _frame!.Width, _frame.Height);
            if (_background == null) throw new IOException(SDL_GetError());

            if (_movie != null) return;
        }
        else if (_scene?.Logo.Animation != null) FilteredLayer.Update(_title, _logo!);

        _clock.Start();
    }

    public bool Draw(SDL_Renderer* renderer, SDL_FRect panel, bool scenery, float expansion, bool crystal)
    {
        if (_background == null) return false;

        if (Still && !scenery && panel.w < panel.h)
        {
            const float fraction = .70f, inset = .07f, logoTop = .47f, logoWidth = .55f;
            const float fullWidth = 1, maxHeight = .66f;
            const byte black = 0;
            var imageHeight = Math.Min(panel.w / fraction * _background->h / _background->w, panel.h * maxHeight);
            var imageWidth = imageHeight * _background->w / _background->h * fraction;
            var source = new SDL_FRect { x = _background->w * (fullWidth - fraction) / HALVES,
                w = _background->w * fraction, h = _background->h };
            var destination = new SDL_FRect { x = panel.x + (panel.w - imageWidth) / HALVES, y = panel.y + inset * panel.h, w = imageWidth, h = imageHeight };
            SDL_SetRenderDrawColor(renderer, black, black, black, byte.MaxValue);
            SDL_RenderFillRect(renderer, &panel);
            SDL_RenderTexture(renderer, _background, &source, &destination);
            var size = Math.Min(panel.w * MAX_RATIO, panel.h * logoWidth);
            DrawLogo(renderer, panel.x + (panel.w - size) / HALVES, panel.y + panel.h * logoTop, size);
            return true;
        }

        var scale = Math.Max(panel.w / _background->w, panel.h / _background->h);
        var w = panel.w / scale;
        var h = panel.h / scale;
        var crop = new SDL_FRect { x = (_background->w - w) / HALVES, y = (_background->h - h) / HALVES, w = w, h = h };
        SDL_RenderTexture(renderer, _background, &crop, &panel);

        if (scenery) return true;

        float full = crystal ? CRYSTAL_RATIO : DEFAULT_RATIO;
        var width = Math.Min(panel.w * MAX_RATIO, panel.h * float.Lerp(COMPACT_RATIO, full, expansion));
        var left = panel.x + (panel.w - width) / HALVES;
        var expandedTop = _page == null ? ICE_TOP : LYRIC_TOP;
        float top = float.Lerp(_page == null ? DEFAULT_INSET : LYRIC_INSET, crystal ? CRYSTAL_TOP : expandedTop, expansion);
        DrawLogo(renderer, left, panel.y + panel.h * top, width);
        return true;
    }

    public void DrawLogo(SDL_Renderer* renderer, float left, float top, float width)
    {
        if (_page == null)
        {
            var target = new SDL_FRect { x = left, y = top, w = width, h = width * _title->h / _title->w };
            SDL_RenderTexture(renderer, _title, null, &target);
        }
        else _DrawLetters(renderer, LETTERS, left, top, width / ATLAS_WIDTH);
    }

    private void _DrawLetters(SDL_Renderer* renderer, Letter[] letters, float left, float top, float unit)
    {
        Array.ForEach(letters, piece =>
        {
            var s = piece.Source;
            var t = piece.Target;
            var src = new SDL_FRect { x = s.X, y = s.Y, w = s.W, h = s.H };
            var dst = new SDL_FRect { x = left + unit * t.X, y = top + unit * t.Y, w = unit * t.W, h = unit * t.H };
            SDL_RenderTexture(renderer, piece.Atlas == SECONDARY_ATLAS ? _page : _title, &src, &dst);
        });
    }

    private bool _disposed;

    public void Dispose()
    {
        if (_disposed) return;

        _disposed = true;
        _stop.Cancel();
        try { Task.WhenAll(_lyricArt ?? Task.CompletedTask, _next ?? Task.CompletedTask).GetAwaiter().GetResult(); }
        catch (OperationCanceledException) { }
        catch (IOException) when (_stop.IsCancellationRequested) { }
        catch (Exception ex) { Console.Error.WriteLine(ex.Message); }

        _lyricArt = _next = null;
        _movie?.Dispose();
        _stop.Dispose();
        _movie = null;
        _scene = null;
        _frame = _logo = _secondPage = null;
        _ReleaseSettings();
        _ReleaseBadges();
        if (_background != null) SDL_DestroyTexture(_background);
        if (_title != null) SDL_DestroyTexture(_title);
        if (_page != null) SDL_DestroyTexture(_page);
        _background = _title = _page = null;
    }
}
