using Boom.Launcher;
using static BitHelper;
using SDL;
using System.Runtime.InteropServices;
using static SDL.SDL3;

namespace Boom;

internal static unsafe class MenuStartup
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }
    private const int BOOT_SPEED = 3, PLAY_SPEED = 1, BYTES_PER_PIXEL = 4, NO_BUTTONS = 0;
    private const int TOP_WINDOW = 0, ORIGIN = 0, NO_HANDLE = 0, POLL_ONLY = 0;
    private const int ATTACH_ERROR = 5, STARTUP_TIMEOUT = 6, LOST_LAUNCHER = 7, PARENT_CHECK_MS = 500;
    private const string LIVE_SAVE_ROOT = "..";
    private const string READY_SUFFIX = "-ready", PARKED_SUFFIX = "-parked", TITLE_SUFFIX = "-title";
    private const string ACTIVATION_SUFFIX = "-activate";
    private const string CANCEL_OPTION = "--cancel-event";
    private const string PREVIEW_PATH = "launcher-title.bmp";
    private const string MENU_OPTION = "--main-menu";
    public static volatile bool Waiting = GameLaunch.Arguments.Contains(MENU_OPTION);
    private static readonly nint PARENT = Waiting && OperatingSystem.IsWindows() &&
        nint.TryParse(Environment.GetEnvironmentVariable("BOOM_LAUNCHER_HWND"), out var parent) ? parent : 0;
    private static nint _child;
    private static int _width, _height, _left;
    private static string? _session;
    private static readonly bool LAUNCHED = PARENT != 0 || MenuPipe.UseForLauncher && Waiting &&
        GameLaunch.Arguments.Contains(CANCEL_OPTION);
    private static readonly bool PRELOADING = LAUNCHED &&
        GameLaunch.Arguments.Contains("--preload");
    private static MenuPipe? _pipe;
    public static IDisposable? Connection => _pipe;
    private static volatile bool _parked;
    private static bool _notified;
    private static long _parkedAt, _pausedTicks;
    internal static MenuPipe? Settings { get; private set; }
    private static volatile MenuPipe.Notice _reply;
    private static LiveOptions? _pendingOptions;
    private static int _mouseToggle;
    internal static bool TakeMouseToggle() => Interlocked.Exchange(ref _mouseToggle, NO_BUTTONS) != NO_BUTTONS;
    private static volatile bool _fullscreen;
    internal static bool WindowFullscreen => _fullscreen;
    internal static bool Request(MenuPipe.Request request, MenuPreview? preview)
    {
        _reply = MenuPipe.Notice.Cancel;
        return Settings?.Send(request.Signal, preview) == true;
    }

    internal static bool Resumed(out ScreenMode mode) => MenuPipe.TryLayout(_reply, out mode);
    private static readonly ManualResetEventSlim PLAYING = new(true);
    private static readonly Lock PAUSE_GATE = new();
    private static int _pauseDepth;
    private static long _pauseOffset;

    internal static void PauseGame(bool pause)
    {
        const int idle = 0, first = 1;
        lock (PAUSE_GATE)
        {
            if (pause)
            {
                if (++_pauseDepth != first) return;

                PLAYING.Reset();
            }
            else if (_pauseDepth == idle || --_pauseDepth != idle) return;

            var now = System.Diagnostics.Stopwatch.GetTimestamp();
            var offset = Volatile.Read(ref _pauseOffset);
            Volatile.Write(ref _pauseOffset, pause ? offset - now : offset + now);
            if (!pause) PLAYING.Set();
        }
    }

    public static long PausedTicks
    {
        get
        {
            var offset = Volatile.Read(ref _pauseOffset);
            return _PreloadTicks + (offset < 0 ? System.Diagnostics.Stopwatch.GetTimestamp() + offset : offset);
        }
    }

    private static long _PreloadTicks => _parked
        ? System.Diagnostics.Stopwatch.GetTimestamp() - _parkedAt : Volatile.Read(ref _pausedTicks);
    private static readonly ManualResetEventSlim RESUME = new(false);
    private static EventWaitHandle? _activate;
    private static ulong _checkParent;

    internal static bool ReturnToLauncher(in SDL_Event e)
    {
        if (!OperatingSystem.IsIOS()) return false;

        if ((SDL_EventType)e.type == SDL_EventType.SDL_EVENT_FINGER_DOWN)
        {
            const int fingersRequired = 3;
            int count;
            var fingers = SDL_GetTouchFingers(e.tfinger.touchID, &count);
            if (fingers == null) return false;

            SDL_free(fingers);
            return count >= fingersRequired;
        }

        const SDL_GamepadButton left = SDL_GamepadButton.SDL_GAMEPAD_BUTTON_LEFT_STICK;
        const SDL_GamepadButton right = SDL_GamepadButton.SDL_GAMEPAD_BUTTON_RIGHT_STICK;
        if ((SDL_EventType)e.type != SDL_EventType.SDL_EVENT_GAMEPAD_BUTTON_DOWN ||
            (SDL_GamepadButton)e.gbutton.button is not (left or right)) return false;

        var pad = SDL_GetGamepadFromID(e.gbutton.which);
        return pad != null && SDL_GetGamepadButton(pad, left) && SDL_GetGamepadButton(pad, right);
    }

    private static uint _heldAtReveal = LAUNCHED ? uint.MaxValue : NO_BUTTONS;
    public static uint FilterInitialButtons(uint buttons, uint confirmMask)
    {
        _heldAtReveal = Mask(_heldAtReveal, Mask(buttons, confirmMask));
        return Without(buttons, _heldAtReveal);
    }

    public static void ParkAtMenu()
    {
        if (!PRELOADING) { Waiting = false; return; }

        _parkedAt = System.Diagnostics.Stopwatch.GetTimestamp();
        _parked = true;
        RESUME.Wait();
    }

    public static void WaitIfParked()
    {
        if (_parked) RESUME.Wait();
        if (PLAYING.IsSet) return;

        PLAYING.Wait();
    }

    public static int Speed => Waiting ? BOOT_SPEED : PLAY_SPEED;

    public static readonly bool CAPTURE = GameLaunch.Arguments.Contains("--title-preview");

    public static void SavePreview(uint[] pixels, int width, int height)
    {
        fixed (uint* data = pixels)
        {
            var surface = SDL_CreateSurfaceFrom(width, height, SDL_PixelFormat.SDL_PIXELFORMAT_ARGB8888, (nint)data, width * BYTES_PER_PIXEL);
            if (surface == null) return;

            SDL_SaveBMP(surface, PREVIEW_PATH);
            SDL_DestroySurface(surface);
        }
    }

    public static EventWaitHandle? OpenCancelEvent()
    {
        if (!Waiting) return null;

        var args = GameLaunch.Arguments;
        var i = Array.IndexOf(args, CANCEL_OPTION);
        if (MenuPipe.UseForLauncher) return i >= 0 && i + 1 < args.Length ? _Connect(args[i + 1]) : null;

        if (!OperatingSystem.IsWindows()) return null;

        if (i < 0 || i + 1 >= args.Length || !EventWaitHandle.TryOpenExisting(args[i + 1], out var handle))
        {
            if (PRELOADING) Environment.Exit(LOST_LAUNCHER);
            return null;
        }

        _session = args[i + 1];
        if (PRELOADING && !EventWaitHandle.TryOpenExisting(_session + ACTIVATION_SUFFIX, out _activate))
            Environment.Exit(LOST_LAUNCHER);

        if (Environment.GetEnvironmentVariable(MenuPipe.SETTINGS) == _session) _ConnectSettings(_session, handle);
        return handle;
    }

    private static void _ConnectSettings(string name, EventWaitHandle handle)
    {
        _pipe = Settings = MenuPipe.Connect(name, notice =>
        {
            if (notice == MenuPipe.Notice.Cancel) handle.Set();
            else if (MenuPipe.LinkSignal(notice)) LiveLink.Receive(notice);
            else _SettingsReply(notice);
        });
    }

    private static EventWaitHandle _Connect(string name)
    {
        var cancel = new ManualResetEvent(false);
        if (PRELOADING) _activate = new ManualResetEvent(false);
        _pipe = MenuPipe.Connect(name, notice =>
        {
            if (notice == MenuPipe.Notice.Cancel) cancel.Set();
            if (notice == MenuPipe.Notice.Activate) _activate?.Set();
            if (notice is MenuPipe.Notice.Fullscreen or MenuPipe.Notice.Windowed)
                _fullscreen = notice == MenuPipe.Notice.Fullscreen;
            _SettingsReply(notice);
        });
        if (Environment.GetEnvironmentVariable(MenuPipe.SETTINGS) == name) Settings = _pipe;
        return cancel;
    }

    private static void _SettingsReply(MenuPipe.Notice notice)
    {
        const int pending = 1;
        if (notice == MenuPipe.LAUNCHER_TO_GAME_MOUSE_TOGGLE) Interlocked.Exchange(ref _mouseToggle, pending);
        else if (MenuPipe.CameraCommand(notice)) GameOverlay.QueueMove(MenuPipe.Movement(notice));
        else if (notice == MenuPipe.LAUNCHER_TO_GAME_PHOTO) GameOverlay.QueuePhoto();
        else if (MenuPipe.ReadOptions(notice, _pendingOptions) is { } options) _pendingOptions = options;
        else if (MenuPipe.TryLayout(notice, out _))
        {
            if (_pendingOptions is { } next) LiveOptions.Current = next;
            _pendingOptions = null;
            _reply = notice;
        }
    }

    public static void TitleLoaded() => _Notify(TITLE_SUFFIX);

    private static void _Notify(string suffix)
    {
        if (MenuPipe.UseForLauncher && _pipe != null)
        {
            _pipe.Send(suffix switch
            {
                TITLE_SUFFIX => MenuPipe.Notice.Title,
                PARKED_SUFFIX => MenuPipe.Notice.Parked,
                READY_SUFFIX => MenuPipe.Notice.Ready,
                _ => throw new ArgumentOutOfRangeException(nameof(suffix))
            });
            return;
        }

        if (!OperatingSystem.IsWindows() || _session == null ||
            !EventWaitHandle.TryOpenExisting(_session + suffix, out var signal)) return;

        using (signal) signal.Set();
    }
    [DllImport("user32", EntryPoint = "GetWindowLongW")] private static extern int _GetWindowLongW(nint hwnd, int index);
    [DllImport("user32", EntryPoint = "SetWindowLongW")] private static extern int _SetWindowLongW(nint hwnd, int index, int value);
    [DllImport("user32", EntryPoint = "SetParent")] private static extern nint _SetParent(nint child, nint parent);
    [DllImport("user32", EntryPoint = "GetParent")] private static extern nint _GetParent(nint child);
    [DllImport("user32", EntryPoint = "GetForegroundWindow")] private static extern nint _GetForegroundWindow();
    [DllImport("user32", EntryPoint = "GetFocus")] private static extern nint _GetFocus();
    [DllImport("user32", EntryPoint = "IsWindow")] private static extern bool _IsWindow(nint hwnd);
    [DllImport("user32", EntryPoint = "SetFocus")] private static extern nint _SetFocus(nint hwnd);
    [DllImport("user32", EntryPoint = "GetClientRect")] private static extern bool _GetClientRect(nint hwnd, out Rect rect);
    [DllImport("user32", EntryPoint = "SetWindowPos")] private static extern bool _SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);

    [DllImport("user32", EntryPoint = "GetWindowRect")] private static extern bool _GetWindowRect(nint hwnd, out Rect rect);

    internal static bool Embedded => _child != 0;
    private static string? _baseTitle;
    private static readonly MenuPipe.MouseCaption MOUSE_CAPTION = new();

    internal static void MouseStatus(MenuPipe.Notice notice)
    {
        if (Embedded) Settings?.Send(notice);
        else MOUSE_CAPTION.Show(notice, Environment.TickCount64);
    }

    internal static void UpdateTitle(SDL_Window* window, WindowIcon icon, FrameRate? lcd = null)
    {
        if (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS()) return;

        icon.Update(window, Embedded, Settings);
        if (FrameRate.Game.SampleTitle(System.Diagnostics.Stopwatch.GetTimestamp(), lcd, VideoOptions.TargetFps) is not int rate) return;

        if (Embedded)
        {
            Settings?.Send(MenuPipe.Rate(rate));
            return;
        }

        _baseTitle ??= SDL_GetWindowTitle(window) ?? string.Empty;
        SDL_SetWindowTitle(window, MOUSE_CAPTION.Apply(MenuPipe.WithRate(_baseTitle, rate), Environment.TickCount64));
    }
    internal static bool ParentForeground => Embedded && _GetForegroundWindow() == PARENT;
    internal static bool LauncherForeground => PLAYING.IsSet && ParentForeground;
    internal static bool ChildFocused => LauncherForeground && _GetFocus() == _child;
    internal static SDL_Point? ChildCenter() => ChildFocused ? _Center(_child) : null;
    private static SDL_Point? _Center(nint window)
    {
        if (!_GetWindowRect(window, out var rect)) return null;

        const int halves = 2;
        return new SDL_Point { x = (rect.Left + rect.Right) / halves, y = (rect.Top + rect.Bottom) / halves };
    }

    internal static SDL_DisplayID MainDisplay(SDL_Window* window)
    {
        if (!Embedded || _Center(PARENT) is not { } center) return SDL_GetDisplayForWindow(window);

        return SDL_GetDisplayForPoint(&center);
    }

    internal static bool Fullscreen(SDL_Window* window, bool enabled)
    {
        if (_child == 0) return SDL_SetWindowFullscreen(window, enabled);

        if (!OperatingSystem.IsWindows() || _session == null ||
            !EventWaitHandle.TryOpenExisting(_session + ScreenLayout.FULLSCREEN_SUFFIX, out var signal)) return false;

        using (signal) return enabled ? signal.Set() : signal.Reset();
    }

    private static bool _Attach(SDL_Window* window)
    {
        fixed (byte* key = SDL_PROP_WINDOW_WIN32_HWND_POINTER)
            _child = SDL_GetPointerProperty(SDL_GetWindowProperties(window), key, NO_HANDLE);
        if (_child == 0) return false;

        const int Style = -16, ExStyle = -20, Child = 0x40000000, Popup = int.MinValue;
        const int OverlappedWindow = 0x00CF0000, AppWindow = 0x40000;
        _SetWindowLongW(_child, Style, Combine(Without(_GetWindowLongW(_child, Style), Combine(Popup, OverlappedWindow)), Child));
        _SetWindowLongW(_child, ExStyle, Without(_GetWindowLongW(_child, ExStyle), AppWindow));
        _SetParent(_child, PARENT);
        return _GetParent(_child) == PARENT && FitWindow();
    }

    public static bool FitWindow()
    {
        if (_child == 0) return true;

        if (!_GetClientRect(PARENT, out var rect)) return false;

        var linked = LiveLink.Split;
        var (left, width) = LiveLink.Bounds(rect.Right, linked);
        if (width > 0 && rect.Bottom > 0 && (_width != width || _height != rect.Bottom || _left != left))
        {
            const uint FrameChanged = 0x20, NoActivate = 0x10;
            if (!_SetWindowPos(_child, TOP_WINDOW, left, ORIGIN, width, rect.Bottom, Combine(FrameChanged, NoActivate))) return false;

            _width = width;
            _left = left;
            _height = rect.Bottom;
        }

        if (PLAYING.IsSet && !LiveLink.Blocked && (_GetFocus() == PARENT || linked && ParentForeground && _GetFocus() != _child))
            _SetFocus(_child);
        return true;
    }

    private static bool _Activate(ulong deadline, Action<int> exit)
    {
        if (_activate == null) return true;

        var now = SDL_GetTicks();
        if (PARENT != 0 && now >= _checkParent)
        {
            if (!_IsWindow(PARENT)) { exit(LOST_LAUNCHER); return false; }

            _checkParent = now + PARENT_CHECK_MS;
        }

        if (!_parked)
        {
            if (now >= deadline) exit(STARTUP_TIMEOUT);
            return false;
        }

        if (!_notified) { _Notify(PARKED_SUFFIX); _notified = true; }

        if (!_activate.WaitOne(POLL_ONLY)) return false;

        _activate.Dispose();
        _activate = null;
        Directory.SetCurrentDirectory(LIVE_SAVE_ROOT);
        Volatile.Write(ref _pausedTicks, System.Diagnostics.Stopwatch.GetTimestamp() - _parkedAt);
        Waiting = false;
        _parked = false;
        RESUME.Set();
        return true;
    }

    public static bool Reveal(SDL_Window* window, bool headless, ulong deadline, Action audio, Action<int> exit)
    {
        if (LAUNCHED) deadline += MenuPipe.STARTUP_GRACE_MS;
        if (!_Activate(deadline, exit) || Waiting && SDL_GetTicks() < deadline) return false;

        if (Waiting && LAUNCHED) { exit(STARTUP_TIMEOUT); return false; }

        Waiting = false;
        if (!headless)
        {
            if (PARENT != 0 && !_Attach(window)) { exit(ATTACH_ERROR); return false; }

            if (!SDL_ShowWindow(window)) { exit(ATTACH_ERROR); return false; }

            if (PARENT == 0) SDL_RaiseWindow(window);
            else FitWindow();
            _Notify(READY_SUFFIX);
            audio();
        }

        return true;
    }
}
