using static BitHelper;
using SDL;
using Boom.Launcher;
using static SDL.SDL3;

namespace Boom.Ctr;

public static unsafe partial class Display
{
    private const int GL_MAJOR = 4, GL_MINOR = 5, DOUBLE_BUFFER = 1, INIT_DELAY_MS = 2, TIMEOUT_MS = 30000;
    private const int POLL_ONLY = 0, INPUT_DELAY_MS = 4, EXIT_NORMAL = 0;
    internal const int EXIT_GRAPHICS = 4;

    private const string HEADLESS_OPTION = "--headless";
    private const string SDL_ERROR = "[display] SDL_Init failed: {0}; running without a window";
    private const string GL_ERROR = "[display] no OpenGL 4.5 context: {0}";

    public static void Run(ManualResetEventSlim exited, string title, Thread main)
    {
        var headless = GameLaunch.Arguments.Contains(HEADLESS_OPTION);
        if (!SDL_Init(Combine(Combine(SDL_InitFlags.SDL_INIT_VIDEO, SDL_InitFlags.SDL_INIT_GAMEPAD), SDL_InitFlags.SDL_INIT_AUDIO)))
        {
            if (Gpu.Vulkan.Requested) { _GraphicsFailure(SDL_GetError()); return; }

            Runtime.Log(string.Format(SDL_ERROR, SDL_GetError()));
            _StartWithoutDisplay(exited, main);
            return;
        }

        var waiting = MenuStartup.Waiting;
        if (!headless && !waiting) DspMixer.OpenOutput();
        if (Gpu.Vulkan.Requested)
        {
            _RunVulkan(exited, title, main, headless, waiting);
            return;
        }

        SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_CONTEXT_MAJOR_VERSION, GL_MAJOR);
        SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_CONTEXT_MINOR_VERSION, GL_MINOR);
        SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_CONTEXT_PROFILE_MASK, (int)SDL_GLProfile.SDL_GL_CONTEXT_PROFILE_CORE);
        SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_DOUBLEBUFFER, DOUBLE_BUFFER);
        var flags = Combine(SDL_WindowFlags.SDL_WINDOW_RESIZABLE, SDL_WindowFlags.SDL_WINDOW_OPENGL);
        if (headless || waiting) flags = Combine(flags, SDL_WindowFlags.SDL_WINDOW_HIDDEN);
        var window = SDL_CreateWindow(title, WIDTH, HEIGHT, flags);
        var context = window == null ? null : SDL_GL_CreateContext(window);
        if (context == null)
        {
            Runtime.Log(string.Format(GL_ERROR, SDL_GetError()));
            _StartWithoutDisplay(exited, main);
            return;
        }

        SDL_GL_MakeCurrent(window, null);
        Gpu.GpuThread.Start(window, context, headless);
        _window = window;
        _ProcessWindow(exited, main, window, headless, waiting);
    }

    private static void _RunVulkan(ManualResetEventSlim exited, string title, Thread main, bool headless, bool waiting)
    {
        var vkFlags = Combine(SDL_WindowFlags.SDL_WINDOW_RESIZABLE, SDL_WindowFlags.SDL_WINDOW_VULKAN);
        if (headless || waiting) vkFlags = Combine(vkFlags, SDL_WindowFlags.SDL_WINDOW_HIDDEN);
        _window = VulkanWindow.Create(title, WIDTH, HEIGHT, vkFlags);
        if (_window == null) { _GraphicsFailure(SDL_GetError()); return; }

        try { Gpu.Vulkan.Open(_window); }
        catch (Exception e) { _GraphicsFailure(e.Message); return; }

        Gpu.GpuThread.Start(_window, null, headless);
        _ProcessWindow(exited, main, _window, headless, waiting);
    }

    private static void _GraphicsFailure(string? message)
    {
        const string prefix = "[display] Vulkan initialization failed: ";
        Runtime.Log(prefix + message);
        DspMixer.CloseOutput();
        SDL_Quit();
        Runtime.Exit(EXIT_GRAPHICS);
    }

    private static void _ProcessWindow(ManualResetEventSlim exited, Thread main, SDL_Window* window, bool headless, bool waiting)
    {
        GameOverlay.Configure(tv: false);
        using var cancel = MenuStartup.OpenCancelEvent();
        using var connection = MenuStartup.Connection;
        try
        {
            if (!_WaitForGraphics(cancel)) { Runtime.Exit(EXIT_NORMAL); return; }

            if ((waiting || Gpu.Vulkan.Requested) && Gpu.GpuThread.Failed) { Runtime.Exit(EXIT_GRAPHICS); return; }

            main.Start();
            _ProcessEvents(exited, window, headless, waiting, cancel);
        }
        finally
        {
            GameOverlay.Stop();
            if (OperatingSystem.IsIOS() && !exited.IsSet) Runtime.Exit(EXIT_GRAPHICS);
            DspMixer.Stop();
            DspMixer.CloseOutput();
            Gpu.GpuThread.Stop();
            if (_secondaryRenderer != null) SDL_DestroyRenderer(_secondaryRenderer);
            SDL_Quit();
        }
    }

    private static bool _WaitForGraphics(EventWaitHandle? cancel)
    {
        var cancelled = false;
        EventPump.RunUntil(() =>
        {
            if (Gpu.GpuThread.Initialized) return true;

            if (cancel?.WaitOne(POLL_ONLY) == true) return cancelled = true;

            SDL_PumpEvents();
            SDL_Delay(INIT_DELAY_MS);
            return false;
        });
        return !cancelled;
    }

    private static void _ProcessEvents(ManualResetEventSlim exited, SDL_Window* window, bool headless, bool waiting,
        EventWaitHandle? cancel)
    {
        using var pads = new HandheldGamepads();
        var prompts = new ButtonPrompts();
        var revision = int.MinValue;
        var style = PromptStyle.Auto;
        var mouseDown = false;
        var deadline = SDL_GetTicks() + TIMEOUT_MS;
        bool Drained() => _Poll(pads, prompts, waiting, ref mouseDown);
        Func<bool> drained = Drained;
        EventPump.RunUntil(() =>
        {
            if (exited.IsSet) return true;

            if (cancel?.WaitOne(POLL_ONLY) == true || !MenuStartup.FitWindow()) { Runtime.Exit(EXIT_NORMAL); return true; }

            if (waiting && MenuStartup.Reveal(window, headless, deadline, DspMixer.OpenOutput, Runtime.Exit))
            {
                GameOverlay.Reload();
                waiting = false;
            }

            var foreground = MenuStartup.LauncherForeground;
            pads.Update(waiting, headless, foreground);
            EventPump.RunUntil(drained);
            _RefreshPrompts(prompts, ref revision, ref style);
            if (!headless && !waiting && !exited.IsSet) _PollInput(window, pads.Handles, foreground, ref mouseDown);

            Thread.Sleep(INPUT_DELAY_MS);
            return false;
        });
    }

    private static void _PollInput(SDL_Window* window, List<nint> pads, bool foreground, ref bool mouseDown)
    {
        MenuStartup.UpdateTitle(window);
        ScreenComposition.Linked = LiveLink.Split;
        ScreenComposition.Mode = TouchWindow.Apply(window, ScreenComposition.Mode, handheld: true,
            openGl: !Gpu.Vulkan.Requested, dualVulkan: Gpu.Vulkan.DualOutput);
        if (VideoOptions.Widescreen)
        {
            int width, height;
            var upper = TouchWindow.Swapped ? TouchWindow.Window : window;
            if (SDL_GetWindowSizeInPixels(upper, &width, &height) && width > 0 && height > 0)
                ScreenComposition.ViewWidth = (int)MathF.Round(WideView.Fit(width, height).Width);
        }
        else ScreenComposition.ViewWidth = ScreenComposition.ORIGINAL_WIDTH;

        if (Gpu.Vulkan.Requested && TouchWindow.Visible && !_SecondaryReady())
            ScreenComposition.Mode = TouchWindow.Apply(window, ScreenMode.SideBySide, handheld: true);

        var embeddedWindowsUnfocused = MenuStartup.Embedded && !foreground && SDL_GetKeyboardFocus() == null;
        if (GameOverlay.Capture(window, pads, ScreenComposition.Mode, static () =>
        {
            lock (GATE) return Launcher.MenuPreview.Handheld(TOP, BOTTOM);
        }, static mode =>
        {
            ScreenComposition.Mode = mode;
            ScreenComposition.Expand = false;
        }) || embeddedWindowsUnfocused)
        {
            mouseDown = false;
            Hid.Keys = NO_INPUT;
            Hid.SetCircle(IDLE, IDLE);
            Hid.Touching = false;
            Hid.SlingAxis = SlingshotDrag.DISABLED;
            LcdRenderer.Pointer = POINTER_OFF;
        }
        else _ReadInput(pads, mouseDown, foreground);
    }

    private static bool _SecondaryReady() => Gpu.Vulkan.DualOutput
        ? Gpu.Vulkan.AttachWindow(TouchWindow.Window) : _DrawSecondary();

    private static void _StartWithoutDisplay(ManualResetEventSlim exited, Thread main)
    {
        Gpu.GpuThread.StartWithout();
        if (MenuStartup.Waiting) Runtime.Exit(EXIT_GRAPHICS);
        else main.Start();
        exited.Wait();
    }

    private static void _RefreshPrompts(ButtonPrompts prompts, ref int revision, ref PromptStyle style)
    {
        var changed = revision != GameOverlay.Revision;
        if (!changed && style == prompts.Style) return;

        if (changed)
        {
            revision = GameOverlay.Revision;
            prompts.Choice = FaceButtonAtlas.LoadChoice(Environment.GetEnvironmentVariable(ControlMap.SETTING));
        }

        style = prompts.Style;
        FaceButtonAtlas.Current = FaceButtonAtlas.Resolve(style, GameOverlay.Controls);
    }

    private static bool _Poll(HandheldGamepads pads, ButtonPrompts prompts, bool waiting, ref bool mouseDown)
    {
        SDL_Event e;
        if (!SDL_PollEvent(&e)) return true;

        if (MenuStartup.ReturnToLauncher(in e)) { Runtime.Exit(EXIT_NORMAL); return true; }

        if (!waiting)
        {
            if (GameOverlay.Handle(e, out var released)) return false;

            var shortcut = GameOverlay.Shortcut(e, released);
            if (shortcut != SDL_Scancode.SDL_SCANCODE_UNKNOWN)
                _LayoutKey(shortcut, SDL_GetModState(), ref mouseDown);
        }

        switch ((SDL_EventType)e.type)
        {
            case SDL_EventType.SDL_EVENT_DISPLAY_ADDED:
            case SDL_EventType.SDL_EVENT_DISPLAY_REMOVED:
                TouchWindow.DisplaysChanged();
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED when TouchWindow.Owns(e.window.windowID):
                mouseDown = false;
                ScreenComposition.Expand = false;
                ScreenComposition.Mode = ScreenMode.SideBySide;
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED:
            case SDL_EventType.SDL_EVENT_QUIT: Runtime.Exit(EXIT_NORMAL); break;
            case SDL_EventType.SDL_EVENT_GAMEPAD_ADDED:
                pads.Add(e.gdevice.which);
                prompts.Connect(e.gdevice.which, SDL_GetGamepadTypeForID(e.gdevice.which));
                break;
            case SDL_EventType.SDL_EVENT_GAMEPAD_BUTTON_DOWN: prompts.Activate(e.gbutton.which); break;
            case SDL_EventType.SDL_EVENT_GAMEPAD_REMOVED: pads.Remove(e.gdevice.which); prompts.Disconnect(e.gdevice.which); break;
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN when !waiting && e.button.button == SDL_BUTTON_LEFT:
                if (TouchWindow.Owns(e.button.windowID))
                {
                    mouseDown = true;
                    break;
                }

                int width, height;
                SDL_GetWindowSize(_window, &width, &height);
                var (left, top, scale) = ScreenComposition.Fit(width, height, ScreenComposition.Current);
                lock (GATE)
                    mouseDown = scale > 0 && !ScreenComposition.ToggleHint((e.button.x - left) / scale, (e.button.y - top) / scale);
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST: mouseDown = false; break;
            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP: mouseDown = false; break;
        }

        return false;
    }

    private static void _LayoutKey(SDL_Scancode code, SDL_Keymod modifiers, ref bool mouseDown)
    {
        if (code == SDL_Scancode.SDL_SCANCODE_F2) ScreenComposition.Expand = !ScreenComposition.Expand;
        if (code == SDL_Scancode.SDL_SCANCODE_F4)
        {
            mouseDown = false;
            if (TouchWindow.Swap(modifiers)) ScreenComposition.Expand = false;
        }

        if (code != SDL_Scancode.SDL_SCANCODE_F3) return;

        mouseDown = false;
        ScreenComposition.Expand = false;
        ScreenComposition.Mode = ScreenComposition.Mode.Next();
    }

    private static SDL_Window* _window;
    internal static void InitPresent() => LcdRenderer.Init();

    private static ScreenComposition.Layer[] _Upload()
    {
        lock (GATE)
        {
            LcdRenderer.Upload(TOP, BOTTOM, LAST_INFO[0].Item1);
            return ScreenComposition.Current;
        }
    }

    private static void _DrawMain(int width, int height) => LcdRenderer.Draw(width, height, ScreenComposition.Current);
    private static void _DrawLower(int width, int height) => LcdRenderer.Draw(width, height, ScreenComposition.LOWER);

    private static uint[]? _lastUpper, _lastLower;
    private static ScreenComposition.Layer[]? _lastLayers;
    private static long _lastChanged;
    private static int _lastSource;
    private static bool _RepeatedFrame(int source)
    {
        const int refresh = 20;
        if (VideoOptions.TargetFps == 0 || ScreenComposition.Expand || !ScreenComposition.Widen) return false;

        var now = System.Diagnostics.Stopwatch.GetTimestamp();
        lock (GATE)
        {
            _lastUpper ??= new uint[TOP.Length];
            _lastLower ??= new uint[BOTTOM.Length];
            if (now - _lastChanged < System.Diagnostics.Stopwatch.Frequency / refresh &&
                source == _lastSource && _lastLayers == ScreenComposition.Current &&
                TOP.AsSpan().SequenceEqual(_lastUpper) && BOTTOM.AsSpan().SequenceEqual(_lastLower)) return true;

            _lastSource = source;
            _lastLayers = ScreenComposition.Current;
            TOP.CopyTo(_lastUpper, FIRST_ITEM);
            BOTTOM.CopyTo(_lastLower, FIRST_ITEM);
            _lastChanged = now;
            return false;
        }
    }

    private static void _PresentOther(bool swapped, ScreenComposition.Layer[] layers, int source)
    {
        int width, height;
        if (!SDL_GetWindowSizeInPixels(TouchWindow.Window, &width, &height) || width <= 0 || height <= 0) return;

        Gpu.Vulkan.SelectWindow(secondary: true);
        try
        {
            Gpu.Vulkan.Resize(width, height);
            LcdRenderer.Draw(width, height, swapped ? layers : ScreenComposition.LOWER);
            Gpu.Vulkan.Present(source, game: swapped);
        }
        finally { Gpu.Vulkan.SelectWindow(secondary: false); }
    }

    private static void _PresentVulkan(int w, int h, bool swapped, int source)
    {
        if (w <= 0 || h <= 0) return;

        Gpu.Vulkan.Resize(w, h);
        var layers = _Upload();
        LcdRenderer.Draw(w, h, swapped ? ScreenComposition.LOWER : layers);
        Gpu.Vulkan.Present(source, game: !swapped);
        if (!Gpu.Vulkan.Attached || !TouchWindow.Visible) return;

        _PresentOther(swapped, layers, source);
    }

    internal static void Present()
    {
        if (Gpu.GpuThread.Headless && !Gpu.Vulkan.Requested) return;

        int w, h;
        SDL_GetWindowSizeInPixels(Gpu.GpuThread.Window, &w, &h);
        var swapped = TouchWindow.Swapped && !ScreenComposition.Expand;
        var source = HashCode.Combine(ScreenComposition.Mode, ScreenComposition.Expand, swapped, ScreenComposition.Widen);
        if (_RepeatedFrame(source)) return;

        if (Gpu.Vulkan.Requested)
        {
            _PresentVulkan(w, h, swapped, source);
            return;
        }

        var current = _Upload();
        LcdRenderer.Draw(w, h, swapped ? ScreenComposition.LOWER : current);
        if (swapped) SDL_GL_SwapWindow(Gpu.GpuThread.Window);
        else GlInterpolation.Submit(Gpu.GpuThread.Window, w, h, source);
        TouchWindow.Present(Gpu.GpuThread.Window, Gpu.GpuThread.Context, swapped ? _DrawMain : _DrawLower,
            swapped ? source : null);
    }
}
