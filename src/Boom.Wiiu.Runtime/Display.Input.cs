using static BitHelper;
using SDL;
using Boom.Wiiu.Gpu;
using static SDL.SDL3;

namespace Boom.Wiiu;

internal static unsafe partial class Display
{
    public static void Run(ManualResetEventSlim exited, bool headless)
    {
        if (!SDL_Init(Combine(Combine(SDL_InitFlags.SDL_INIT_VIDEO, SDL_InitFlags.SDL_INIT_GAMEPAD), SDL_InitFlags.SDL_INIT_AUDIO)))
        {
            if (Vulkan.Requested) { _VulkanFailure(SDL_GetError()); return; }

            Log.Write(string.Format(INIT_ERROR, SDL_GetError()));
            GpuThread.StartWithout();
            if (MenuStartup.Waiting) Threads.Exit(DISPLAY_ERROR);
            exited.Wait();
            return;
        }

        if (Vulkan.Requested)
        {
            _RunVulkan(exited, headless);
            return;
        }

        SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_CONTEXT_MAJOR_VERSION, GL_MAJOR);
        SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_CONTEXT_MINOR_VERSION, GL_MINOR);
        SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_CONTEXT_PROFILE_MASK, (int)SDL_GLProfile.SDL_GL_CONTEXT_PROFILE_CORE);
        SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_DOUBLEBUFFER, DOUBLE_BUFFER);
        var flags = Combine(SDL_WindowFlags.SDL_WINDOW_RESIZABLE, SDL_WindowFlags.SDL_WINDOW_OPENGL);
        var waiting = MenuStartup.Waiting;
        if (headless || waiting) flags = Combine(flags, SDL_WindowFlags.SDL_WINDOW_HIDDEN);
        var window = SDL_CreateWindow(WINDOW_NAME, WIDTH, HEIGHT, flags);
        var context = window == null ? null : SDL_GL_CreateContext(window);
        if (context == null)
        {
            Log.Write(string.Format(CONTEXT_ERROR, SDL_GetError()));
            GpuThread.StartWithout();
            if (MenuStartup.Waiting) Threads.Exit(DISPLAY_ERROR);
            exited.Wait();
            return;
        }

        SDL_GL_MakeCurrent(window, null);
        GpuThread.Start(window, context, headless);
        if (!headless && !waiting) Audio.Ax.OpenOutput();
        _PumpWindow(window, exited, headless, waiting);
    }

    private static void _VulkanFailure(string? message)
    {
        const string prefix = "[display] Vulkan initialization failed: ";
        Log.Write(prefix + message);
        Threads.Exit(DISPLAY_ERROR);
        GpuThread.StartWithout();
    }

    private static void _RunVulkan(ManualResetEventSlim exited, bool headless)
    {
        var waiting = MenuStartup.Waiting;
        var flags = Combine(SDL_WindowFlags.SDL_WINDOW_RESIZABLE, SDL_WindowFlags.SDL_WINDOW_VULKAN);
        if (headless || waiting) flags = Combine(flags, SDL_WindowFlags.SDL_WINDOW_HIDDEN);
        var window = SDL_CreateWindow(WINDOW_NAME, WIDTH, HEIGHT, flags);
        if (window == null) { _VulkanFailure(SDL_GetError()); return; }

        try { Vulkan.Open(window); }
        catch (Exception e)
        {
            _VulkanFailure(e.Message);
            SDL_DestroyWindow(window);
            return;
        }

        GpuThread.Start(window, null, headless);
        try
        {
            if (!headless && !waiting) Audio.Ax.OpenOutput();
            _PumpWindow(window, exited, headless, waiting);
        }
        finally
        {
            if (GpuThread.StopVulkan())
            {
                Vulkan.Close();
                SDL_DestroyWindow(window);
            }
        }
    }

    private static void _PumpWindow(SDL_Window* window, ManualResetEventSlim exited, bool headless, bool waiting)
    {
        var pads = new List<nint>();
        Log.Write(WINDOW_LOG);

        using var cancel = MenuStartup.OpenCancelEvent();
        using var connection = MenuStartup.Connection;
        var deadline = SDL_GetTicks() + WINDOW_TIMEOUT;
        bool Drained() => _PollEvent(window, waiting, pads);

        bool Pump()
        {
            if (exited.IsSet) return true;

            if (waiting && GpuThread.Failed)
            {
                Threads.Exit(DISPLAY_ERROR);
                return true;
            }

            if (cancel?.WaitOne(POLL) == true || !MenuStartup.FitWindow())
            {
                Threads.Exit(EXIT_OK);
                return true;
            }

            if (waiting && MenuStartup.Reveal(window, headless, deadline, Audio.Ax.OpenOutput, Threads.Exit)) waiting = false;
            EventPump.RunUntil(Drained);
            if (!headless && !waiting && !exited.IsSet)
            {
                _mode = TouchWindow.Apply(window, _mode, handheld: false);
                _PollInput(window, pads);
            }

            return exited.Wait(POLL_INTERVAL);
        }

        EventPump.RunUntil(Pump);
    }

    private static bool _PollEvent(SDL_Window* window, bool waiting, List<nint> pads)
    {
        SDL_Event e;
        if (!SDL_PollEvent(&e)) return true;

        if (!waiting)
        {
            var mode = _mode;
            var expanded = _expand;
            var handled = GameOverlay.Handle(e, window, ref mode, ref expanded, Audio.Ax.SetVolume, Threads.Exit, handheld: false);
            _mode = Vulkan.Requested && mode.Separate()
                ? _mode == ScreenMode.Single
                    ? ScreenMode.SideBySide
                    : ScreenMode.Single
                : mode;
            _expand = expanded;
            if (handled) return false;
        }

        switch ((SDL_EventType)e.type)
        {
            case SDL_EventType.SDL_EVENT_DISPLAY_ADDED:
            case SDL_EventType.SDL_EVENT_DISPLAY_REMOVED:
                TouchWindow.DisplaysChanged();
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED when TouchWindow.Owns(e.window.windowID):
                _expand = false;
                _mode = ScreenMode.SideBySide;
                break;
            case SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED:
            case SDL_EventType.SDL_EVENT_QUIT:
                Log.Write(CLOSE_LOG);
                Threads.Exit(EXIT_OK);
                return true;
            case SDL_EventType.SDL_EVENT_KEY_DOWN when !waiting && !e.key.repeat:
                _LayoutKey(e.key.scancode, e.key.mod);
                break;
            case SDL_EventType.SDL_EVENT_GAMEPAD_ADDED:
                var pad = SDL_OpenGamepad(e.gdevice.which);
                if (pad != null) pads.Add((nint)pad);
                break;
        }

        return false;
    }

    private static void _LayoutKey(SDL_Scancode code, SDL_Keymod modifiers)
    {
        if (code == SDL_Scancode.SDL_SCANCODE_F2) _expand = !_expand;
        if (code == SDL_Scancode.SDL_SCANCODE_F4 && TouchWindow.Swap(modifiers)) _expand = false;
        if (code != SDL_Scancode.SDL_SCANCODE_F3) return;

        _expand = false;
        _mode = _ConstrainVulkanLayout(_mode.Next());
    }

    private static void _PollInput(SDL_Window* window, List<nint> pads)
    {
        GameOverlay.NativePause = NativePause.Visible;
        if (GameOverlay.Capture(pads, GpuThread.PostMenu, _mode, _expand, handheld: false))
        {
            _ClearInput();
            return;
        }

        uint buttonsDown = _ReadButtons(pads, out var lx, out var ly, out var rx, out var ry);

        float mx, my;
        var buttons = SDL_GetMouseState(&mx, &my);
        int ww, wh;
        var secondary = TouchWindow.HasMouse;
        if (secondary) window = TouchWindow.Window;
        SDL_GetWindowSize(window, &ww, &wh);
        var mouse = SDL_GetMouseFocus() == window && HasAny((uint)buttons, LEFT_MOUSE);
        var padWindow = secondary != TouchWindow.Swapped;
        var click = mouse && !padWindow && MenuPanel.HitButton(mx, my, ww, wh, Screens().Tv);
        bool Pressed(uint mask) => HasAny(buttonsDown, mask);
        const int root = 0, hidden = -1;
        var consumed = GameOverlay.RoutePause(GameOverlay.NativePause ? root : hidden, false,
            Pressed(UP), Pressed(DOWN), ly, Pressed(A), Pressed(Combine(B, PLUS)), click);
        if (!GameOverlay.Open) MenuPanel.PauseEntry(GameOverlay.NativePause, GameOverlay.NAVIGATION.Focused);
        if (consumed) { _ClearInput(); return; }

        Misc.HostButtons = MenuStartup.FilterInitialButtons(buttonsDown, Combine(A, PLUS));
        Misc.SetSticks(lx, ly, rx, ry);
        Misc.Touch = mouse ? TouchAt(mx, my, ww, wh, padWindow) : NO_INPUT;
    }

    private static void _ClearInput()
    {
        Misc.HostButtons = NO_INPUT;
        Misc.SetSticks(NO_INPUT, NO_INPUT, NO_INPUT, NO_INPUT);
        Misc.Touch = NO_INPUT;
    }

    private const uint A = 0x8000, B = 0x4000, X = 0x2000, Y = 0x1000, LEFT = 0x0800, RIGHT = 0x0400, UP = 0x0200, DOWN = 0x0100;
    private const uint ZL = 0x0080, ZR = 0x0040, L = 0x0020, R = 0x0010, PLUS = 0x0008, MINUS = 0x0004, STICK_R = 0x20000, STICK_L = 0x40000;

    private const uint STICK_BIT_UP = 0x01000000, STICK_BIT_DOWN = 0x02000000, STICK_BIT_LEFT = 0x04000000, STICK_BIT_RIGHT = 0x08000000;

    public static uint ButtonByName(string name) => name.ToUpperInvariant() switch
    {
        nameof(A) => A, nameof(B) => B, nameof(X) => X, nameof(Y) => Y, nameof(LEFT) => LEFT, nameof(RIGHT) => RIGHT, nameof(UP) => UP, nameof(DOWN) => DOWN,
        nameof(ZL) => ZL, nameof(ZR) => ZR, nameof(L) => L, nameof(R) => R, nameof(PLUS) or PLUS_KEY => PLUS, nameof(MINUS) or MINUS_KEY => MINUS,
        STICK_UP => STICK_BIT_UP, STICK_DOWN => STICK_BIT_DOWN, STICK_LEFT => STICK_BIT_LEFT, STICK_RIGHT => STICK_BIT_RIGHT,
        _ => throw new ArgumentException($"unknown button {name}"),
    };

    private static uint _ReadButtons(List<nint> pads, out float lx, out float ly, out float rx, out float ry)
    {
        uint b = NO_INPUT;
        lx = ly = rx = ry = NO_INPUT;
        int numKeys;
        var keys = SDL_GetKeyboardState(&numKeys);
        var count = numKeys;
        bool K(SDL_Scancode s) => (int)s < count && keys[(int)s];

        if (K(SDL_Scancode.SDL_SCANCODE_Z) || K(SDL_Scancode.SDL_SCANCODE_SPACE)) b = Combine(b, A);
        if (K(SDL_Scancode.SDL_SCANCODE_X) || K(SDL_Scancode.SDL_SCANCODE_BACKSPACE)) b = Combine(b, B);
        if (K(SDL_Scancode.SDL_SCANCODE_C)) b = Combine(b, X);
        if (K(SDL_Scancode.SDL_SCANCODE_V)) b = Combine(b, Y);
        b = _KeyboardExtras(keys, count, b);
        if (K(SDL_Scancode.SDL_SCANCODE_W)) ly = FULL_AXIS;
        if (K(SDL_Scancode.SDL_SCANCODE_S)) ly = -FULL_AXIS;
        if (K(SDL_Scancode.SDL_SCANCODE_A)) lx = -FULL_AXIS;
        if (K(SDL_Scancode.SDL_SCANCODE_D)) lx = FULL_AXIS;

        if (pads.Count == 0) return b;

        return _ReadPads(pads, NO_INPUT, pads.Count, b, ref lx, ref ly, ref rx, ref ry);
    }

    private static uint _KeyboardExtras(SDLBool* keys, int count, uint b)
    {
        bool K(SDL_Scancode s) => (int)s < count && keys[(int)s];
        if (K(SDL_Scancode.SDL_SCANCODE_Q)) b = Combine(b, L);
        if (K(SDL_Scancode.SDL_SCANCODE_E)) b = Combine(b, R);
        if (K(SDL_Scancode.SDL_SCANCODE_1)) b = Combine(b, ZL);
        if (K(SDL_Scancode.SDL_SCANCODE_3)) b = Combine(b, ZR);
        if (K(SDL_Scancode.SDL_SCANCODE_RETURN) || K(SDL_Scancode.SDL_SCANCODE_ESCAPE)) b = Combine(b, PLUS);
        if (K(SDL_Scancode.SDL_SCANCODE_TAB)) b = Combine(b, MINUS);
        if (K(SDL_Scancode.SDL_SCANCODE_UP)) b = Combine(b, UP);
        if (K(SDL_Scancode.SDL_SCANCODE_DOWN)) b = Combine(b, DOWN);
        if (K(SDL_Scancode.SDL_SCANCODE_LEFT)) b = Combine(b, LEFT);
        if (K(SDL_Scancode.SDL_SCANCODE_RIGHT)) b = Combine(b, RIGHT);
        return b;
    }

    private static uint _ReadPads(List<nint> pads, int start, int end, uint b, ref float lx, ref float ly, ref float rx, ref float ry)
    {
        const int halves = 2;
        if (start >= end) return b;

        var index = start + (end - start) / halves;
        b = _ReadPads(pads, start, index, b, ref lx, ref ly, ref rx, ref ry);
        var pad = (SDL_Gamepad*)pads[index];
        b = _PadButtons(pad, b);
        float Axis(SDL_GamepadAxis a)
        {
            var v = SDL_GetGamepadAxis(pad, a) / AXIS_MAX;
            return MathF.Abs(v) < GameOverlay.DeadZone ? NO_INPUT : Math.Clamp(v, -FULL_AXIS, FULL_AXIS);
        }

        lx = lx != 0 ? lx : Axis(SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTX);
        ly = ly != 0 ? ly : -Axis(SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTY);
        rx = Axis(SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTX);
        ry = -Axis(SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTY);
        return _ReadPads(pads, index + 1, end, b, ref lx, ref ly, ref rx, ref ry);
    }

    private static uint _PadButtons(SDL_Gamepad* pad, uint b)
    {
        bool G(SDL_GamepadButton btn) => SDL_GetGamepadButton(pad, btn);
        if (G(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_EAST)) b = Combine(b, A);
        if (G(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_SOUTH)) b = Combine(b, B);
        if (G(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_NORTH)) b = Combine(b, X);
        if (G(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_WEST)) b = Combine(b, Y);
        if (G(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_LEFT_SHOULDER)) b = Combine(b, L);
        if (G(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_RIGHT_SHOULDER)) b = Combine(b, R);
        if (G(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START)) b = Combine(b, PLUS);
        if (G(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_BACK)) b = Combine(b, MINUS);
        if (G(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_UP)) b = Combine(b, UP);
        if (G(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_DOWN)) b = Combine(b, DOWN);
        if (G(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_LEFT)) b = Combine(b, LEFT);
        if (G(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_RIGHT)) b = Combine(b, RIGHT);
        return _PadTriggers(pad, b);
    }

    private static uint _PadTriggers(SDL_Gamepad* pad, uint b)
    {
        if (GameOverlay.Stick(pad, left: true)) b = Combine(b, STICK_L);
        if (GameOverlay.Stick(pad, left: false)) b = Combine(b, STICK_R);
        if (SDL_GetGamepadAxis(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFT_TRIGGER) > TRIGGER_THRESHOLD) b = Combine(b, ZL);
        if (SDL_GetGamepadAxis(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHT_TRIGGER) > TRIGGER_THRESHOLD) b = Combine(b, ZR);
        return b;
    }
}
