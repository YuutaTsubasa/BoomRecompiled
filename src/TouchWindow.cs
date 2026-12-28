using SDL;
using Boom.Launcher;
using static BitHelper;
using static SDL.SDL3;

namespace Boom;

internal static unsafe class TouchWindow
{
    private const string CLICK_THROUGH = "SDL_MOUSE_FOCUS_CLICKTHROUGH", ENABLED = "1";
    private const string TOUCH_TITLE = "Boom Recompiled - Touch Screen", PAD_TITLE = "Boom Recompiled - GamePad";
    private const int AUTO = 0;
    private const int WIDTH = 640, TOUCH_HEIGHT = 480, PAD_HEIGHT = 360, NO_VSYNC = 0;
    private static SDL_Window* _window;
    private static volatile bool _visible, _failed;
    private static bool _fullscreen, _changed;
    private static ScreenMode? _applied;
    private static bool _singleFullscreen;

    private static void _SyncWindow(SDL_Window* main, ScreenMode mode)
    {
        if (MenuStartup.Settings is not { } pipe) return;

        if (MenuStartup.Embedded)
        {
            if (_applied?.Separate() != mode.Separate())
                pipe.Send(mode.Separate() ? MenuPipe.Notice.Separate : MenuPipe.Notice.Joined);
            return;
        }

        var requested = !mode.Separate() && MenuStartup.WindowFullscreen;
        if (_singleFullscreen == requested) return;

        if (!SDL_SetWindowFullscreen(main, requested)) return;

        _singleFullscreen = requested;
    }

    internal static bool Owns(SDL_WindowID id) => _window != null && id == SDL_GetWindowID(_window);
    internal static bool HasMouse => _visible && SDL_GetMouseFocus() == _window;
    internal static SDL_Window* Window => _window;

    internal static void ReloadDisplays()
    {
        var pair = DisplayPair.Load(SETTINGS_PATH);
        if (pair == _preference) return;

        _preference = pair;
        _changed = true;
    }

    internal static void DisplaysChanged() => _changed = true;

    private static readonly string? SETTINGS_PATH = Environment.GetEnvironmentVariable(DisplayPair.SETTINGS);
    private static DisplayPair _preference = DisplayPair.Load(SETTINGS_PATH);
    private static DisplayPair _active;
    private static volatile bool _swapped;
    internal static bool Swapped => _swapped;
    internal static bool Visible => _visible;

    internal static bool Swap(SDL_Keymod modifiers)
    {
        if (!_fullscreen || !_visible || HasAny((int)modifiers, (int)SDL_Keymod.SDL_KMOD_ALT)) return false;

        _swapped = !_swapped;
        _active = new(_active.Touch, _active.Main);
        _preference = _active;
        if (SETTINGS_PATH == null) return true;

        try { _preference.Save(SETTINGS_PATH); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"[display] Could not save the display assignment: {e.Message}");
        }

        return true;
    }

    private static bool _Open(bool handheld, bool openGl, bool nativeSurface)
    {
        var flags = Combine(SDL_WindowFlags.SDL_WINDOW_RESIZABLE, SDL_WindowFlags.SDL_WINDOW_HIDDEN);
        if (openGl) flags = Combine(flags, SDL_WindowFlags.SDL_WINDOW_OPENGL);
        var title = handheld ? TOUCH_TITLE : PAD_TITLE;
        var height = handheld ? TOUCH_HEIGHT : PAD_HEIGHT;
        _window = nativeSurface
            ? VulkanWindow.Create(title, WIDTH, height, Combine(flags, SDL_WindowFlags.SDL_WINDOW_VULKAN))
            : SDL_CreateWindow(title, WIDTH, height, flags);
        return _window != null;
    }

    internal static ScreenMode Apply(SDL_Window* main, ScreenMode mode, bool handheld, bool openGl = true, bool dualVulkan = false)
    {
        if (_failed)
        {
            _failed = false;
            mode = ScreenMode.SideBySide;
        }

        if (_applied == mode && !_changed)
        {
            _SyncWindow(main, mode);
            return mode;
        }

        _changed = false;
        if (_fullscreen)
        {
            MenuStartup.Fullscreen(main, false);
            SDL_SetWindowFullscreen(_window, false);
            _fullscreen = false;
            _swapped = false;
        }

        _SyncWindow(main, mode);
        _applied = mode;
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

        if (_window == null && !_Open(handheld, openGl, !openGl && (!handheld || dualVulkan))) return _Fallback();

        return _Show(main, mode);
    }

    private static ScreenMode _Show(SDL_Window* main, ScreenMode mode)
    {
        var ids = DisplayList.Read();
        var current = DisplayList.Number(ids, MenuStartup.MainDisplay(main));
        var previous = _visible ? DisplayList.Number(ids, SDL_GetDisplayForWindow(_window)) : AUTO;
        var requested = mode == ScreenMode.DualFullscreen ? _preference : default;
        _active = requested.Resolve(ids.Length, current, previous);
        var reverse = current == _active.Touch;
        var other = DisplayList.Id(ids, reverse ? _active.Main : _active.Touch);
        if (other != default) DisplayList.Center(_window, other);

        if (!_visible && !SDL_ShowWindow(_window)) return _Fallback();

        SDL_SetHint(CLICK_THROUGH, ENABLED);
        _visible = true;
        if (mode != ScreenMode.DualFullscreen || other == default || current == 0) return mode;

        if (!reverse && current != _active.Main && !MenuStartup.Embedded &&
            !DisplayList.Center(main, DisplayList.Id(ids, _active.Main))) return mode;

        SDL_SyncWindow(_window);
        if (SDL_GetDisplayForWindow(_window) != other || !SDL_SetWindowFullscreen(_window, true)) return mode;

        _fullscreen = MenuStartup.Fullscreen(main, true);
        if (!_fullscreen) SDL_SetWindowFullscreen(_window, false);
        _swapped = _fullscreen && reverse;
        return mode;
    }

    private static ScreenMode _Fallback()
    {
        Console.Error.WriteLine($"[display] Cannot open touch window: {SDL_GetError()}");
        _applied = null;
        return ScreenMode.Single;
    }

    internal static void Present(SDL_Window* main, SDL_GLContextState* context, Action<int, int> draw, int? interpolate = null)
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
            bool shown = interpolate is { } source
                ? GlInterpolation.Submit(_window, width, height, source)
                : SDL_GL_SwapWindow(_window);
            if (!shown) _failed = true;
        }
        finally
        {
            if (!SDL_GL_MakeCurrent(main, context)) throw new InvalidOperationException(SDL_GetError());
        }
    }
}
