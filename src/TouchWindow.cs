using SDL;
using static BitHelper;
using static SDL.SDL3;

namespace Boom;

internal static unsafe class TouchWindow
{
    private const string CLICK_THROUGH = "SDL_MOUSE_FOCUS_CLICKTHROUGH", ENABLED = "1";
    private const string TOUCH_TITLE = "Boom Recompiled - Touch Screen", PAD_TITLE = "Boom Recompiled - GamePad";
    private const int WIDTH = 640, TOUCH_HEIGHT = 480, PAD_HEIGHT = 360, NO_VSYNC = 0;
    private static SDL_Window* _window;
    private static volatile bool _visible, _failed;
    private static bool _fullscreen, _changed;
    private static ScreenMode? _applied;

    internal static bool Owns(SDL_WindowID id) => _window != null && id == SDL_GetWindowID(_window);
    internal static bool HasMouse => _visible && SDL_GetMouseFocus() == _window;
    internal static SDL_Window* Window => _window;

    internal static void DisplaysChanged() => _changed = true;

    private static SDL_DisplayID _OtherDisplay(SDL_DisplayID main)
    {
        int count;
        var displays = SDL_GetDisplays(&count);
        if (displays == null) return default;

        try
        {
            var ids = new ReadOnlySpan<SDL_DisplayID>(displays, count);
            var current = _visible ? SDL_GetDisplayForWindow(_window) : main;
            if (current != main && ids.Contains(current)) return current;

            return ids.ToArray().FirstOrDefault(id => id != main);
        }
        finally { SDL_free(displays); }
    }

    private static bool _Open(bool handheld)
    {
        var flags = Combine(SDL_WindowFlags.SDL_WINDOW_RESIZABLE, SDL_WindowFlags.SDL_WINDOW_OPENGL);
        _window = SDL_CreateWindow(handheld ? TOUCH_TITLE : PAD_TITLE, WIDTH, handheld ? TOUCH_HEIGHT : PAD_HEIGHT,
            Combine(flags, SDL_WindowFlags.SDL_WINDOW_HIDDEN));
        return _window != null;
    }

    internal static ScreenMode Apply(SDL_Window* main, ScreenMode mode, bool handheld)
    {
        if (_failed)
        {
            _failed = false;
            mode = ScreenMode.SideBySide;
        }

        if (_applied == mode && !_changed) return mode;

        _changed = false;
        _applied = mode;
        if (_fullscreen)
        {
            MenuStartup.Fullscreen(main, false);
            SDL_SetWindowFullscreen(_window, false);
            _fullscreen = false;
        }

        if (!mode.Separate())
        {
            if (_visible)
            {
                _visible = false;
                SDL_HideWindow(_window);
                SDL_ResetHint(CLICK_THROUGH);
            }

            return mode;
        }

        if (_window == null && !_Open(handheld)) return _Fallback();

        return _Show(main, mode);
    }

    private static ScreenMode _Show(SDL_Window* main, ScreenMode mode)
    {
        var primary = MenuStartup.MainDisplay(main);
        var other = _OtherDisplay(primary);
        if (other != default && (!_visible || SDL_GetDisplayForWindow(_window) != other))
        {
            var centered = SDL_WINDOWPOS_CENTERED_DISPLAY(other);
            SDL_SetWindowPosition(_window, centered, centered);
        }

        if (!_visible && !SDL_ShowWindow(_window)) return _Fallback();

        SDL_SetHint(CLICK_THROUGH, ENABLED);
        _visible = true;
        if (mode != ScreenMode.DualFullscreen || other == default || primary == default) return mode;

        SDL_SyncWindow(_window);
        if (SDL_GetDisplayForWindow(_window) != other || !SDL_SetWindowFullscreen(_window, true)) return mode;

        _fullscreen = MenuStartup.Fullscreen(main, true);
        if (!_fullscreen) SDL_SetWindowFullscreen(_window, false);
        return mode;
    }

    private static ScreenMode _Fallback()
    {
        Console.Error.WriteLine($"[display] Cannot open touch window: {SDL_GetError()}");
        _applied = ScreenMode.Single;
        return ScreenMode.Single;
    }

    internal static void Present(SDL_Window* main, SDL_GLContextState* context, Action<int, int> draw)
    {
        if (!_visible || _failed) return;

        if (!SDL_GL_MakeCurrent(_window, context))
        {
            Console.Error.WriteLine($"[display] Cannot bind touch window: {SDL_GetError()}");
            _failed = true;
            return;
        }

        try
        {
            int width, height;
            SDL_GL_SetSwapInterval(NO_VSYNC);
            if (!SDL_GetWindowSizeInPixels(_window, &width, &height) || width <= 0 || height <= 0) return;

            draw(width, height);
            if (!SDL_GL_SwapWindow(_window)) _failed = true;
        }
        finally
        {
            if (!SDL_GL_MakeCurrent(main, context)) throw new InvalidOperationException(SDL_GetError());
        }
    }
}
