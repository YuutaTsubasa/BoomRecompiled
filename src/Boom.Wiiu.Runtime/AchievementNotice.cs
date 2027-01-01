using System.Text.Json;
using Boom.Launcher;
using SDL;
using static SDL.SDL3;

namespace Boom.Wiiu;

internal sealed unsafe class AchievementNotice : IDisposable
{
    private const int WIDTH = 458, HEIGHT = 86, MARGIN = 18, STRIPE = 6, INSET = 22, LINE = WIDTH - INSET * 2;
    private const int STEP = 1, ORIGIN = 0, HEADING_SIZE = 15, TITLE_SIZE = 24, HEADER_Y = 13, TITLE_Y = 39;
    private const byte RED = 16, GREEN = 34, BLUE = 59, GOLD = 208, HONEY = 68, FULL = 255;
    private const long DURATION = 3900;
    private const string HEADING = "ACHIEVEMENT UNLOCKED    /    ", FOLDER = "Fonts", IMAGE = "UiFont.png", DATA = "UiFont.json";
    private const string ERROR = "[achievement] Notification unavailable: ";
    private readonly Queue<int> _queue = new();
    private SDL_Window* _popup;
    private long _until;

    internal void Update(SDL_Window* parent, bool waiting, bool headless, bool foreground)
    {
        if (waiting || !LyricEvents.Enabled) return;

        var added = LyricEvents.Poll();
        if (headless) return;

        Array.ForEach(added, _queue.Enqueue);
        var now = Environment.TickCount64;
        var visible = !GameOverlay.InSettings && (MenuStartup.Embedded ? foreground : SDL_GetKeyboardFocus() == parent);
        if (_popup != null && (!visible || now >= _until)) Dispose();
        if (!visible || _popup != null || !_queue.TryDequeue(out int id)) return;

        _until = now + DURATION;
        var achievement = LyricAchievement.All[id - STEP];
        try
        {
            if (_Open(parent, achievement)) return;

            Log.Write(ERROR + SDL_GetError());
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Write(ERROR + error.Message);
        }

        Dispose();
    }

    private bool _Open(SDL_Window* parent, LyricAchievement achievement)
    {
        var root = Environment.GetEnvironmentVariable(LyricRecord.FONT_ROOT) ?? AppContext.BaseDirectory;
        var dir = Path.Combine(root, FOLDER);
        var metrics = JsonSerializer.Deserialize<UiMetrics>(File.ReadAllText(Path.Combine(dir, DATA)));
        int width, height;
        SDL_GetWindowSize(parent, &width, &height);
        int x = Math.Max(ORIGIN, width - WIDTH - MARGIN), y = Math.Max(ORIGIN, height - HEIGHT - MARGIN);
        _popup = SDL_CreatePopupWindow(parent, x, y, WIDTH, HEIGHT, SDL_WindowFlags.SDL_WINDOW_TOOLTIP);
        if (_popup == null) return false;

        var surface = SDL_GetWindowSurface(_popup);
        if (surface == null) return false;

        var renderer = SDL_CreateSoftwareRenderer(surface);
        if (renderer == null) return false;

        try { return _Render(renderer, achievement, metrics, dir) && SDL_UpdateWindowSurface(_popup); }
        finally { SDL_DestroyRenderer(renderer); }
    }

    private static bool _Render(SDL_Renderer* renderer, LyricAchievement item, UiMetrics metrics, string dir)
    {
        var image = SDL_LoadPNG(Path.Combine(dir, IMAGE));
        if (image == null) return false;

        var font = SDL_CreateTextureFromSurface(renderer, image);
        SDL_DestroySurface(image);
        if (font == null) return false;

        SDL_SetRenderDrawColor(renderer, RED, GREEN, BLUE, FULL);
        SDL_RenderClear(renderer);
        SDL_SetRenderDrawColor(renderer, FULL, GOLD, HONEY, FULL);
        var bar = new SDL_FRect { w = STRIPE, h = HEIGHT };
        SDL_RenderFillRect(renderer, &bar);
        SDL_SetTextureColorMod(font, FULL, GOLD, HONEY);
        metrics.Draw(renderer, font, INSET, HEADER_Y, HEADING_SIZE, HEADING + item.Category.ToUpperInvariant(),
            LINE, Face.ExtraBold, true);
        SDL_SetTextureColorMod(font, FULL, FULL, FULL);
        metrics.Draw(renderer, font, INSET, TITLE_Y, TITLE_SIZE, item.Title, LINE, Face.BlackItalic, true);
        return SDL_RenderPresent(renderer);
    }

    public void Dispose()
    {
        if (_popup == null) return;

        SDL_DestroyWindow(_popup);
        _popup = null;
    }
}
