using static BitHelper;
using SDL;
using Boom.Wiiu.Gpu;
using static SDL.SDL3;
using static Boom.Wiiu.VpadButtons;

namespace Boom.Wiiu;

internal static unsafe partial class Display
{
    public static void Run(ManualResetEventSlim exited, bool headless)
    {
        try { _Run(exited, headless); }
        finally
        {
            Launcher.LyricEvents.Flush();
            GameOverlay.Stop();
            if (OperatingSystem.IsIOS())
            {
                if (!exited.IsSet) Threads.Exit(DISPLAY_ERROR);
                Audio.Ax.CloseOutput();
                SDL_Quit();
            }
        }
    }

    private static void _Run(ManualResetEventSlim exited, bool headless)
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
        var window = VulkanWindow.Create(WINDOW_NAME, WIDTH, HEIGHT, flags);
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
                if (TouchWindow.Window != null) SDL_DestroyWindow(TouchWindow.Window);
                SDL_DestroyWindow(window);
            }
        }
    }

    private static CoopLayout _coopLayout = null!;

    private static void _UpdateCoop(bool waiting, bool headless)
    {
        if (waiting || headless || MenuStartup.Settings == null) return;

        bool joined = Runtime.Coop?.Active == true;
        if (joined == _coopLayout.Active) return;

        (_mode, _expand) = _coopLayout.Update(joined, _mode, _expand);
    }

    private static void _PumpWindow(SDL_Window* window, ManualResetEventSlim exited, bool headless, bool waiting)
    {
        GameOverlay.Configure(tv: true);
        _coopLayout = new(Environment.GetEnvironmentVariable(ControlMap.SETTING));
        using var awards = Launcher.LyricEvents.Notice();
        using var players = new LocalPlayers(window);
        using var embeddedInput = new EmbeddedGamepadInput();
        using var performance = new EmbeddedPerformance();
        Log.Write(WINDOW_LOG);

        using var cancel = MenuStartup.OpenCancelEvent();
        using var connection = MenuStartup.Connection;
        var deadline = SDL_GetTicks() + WINDOW_TIMEOUT;
        bool Drained() => _PollEvent(waiting, players);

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

            if (waiting && MenuStartup.Reveal(window, headless, deadline, Audio.Ax.OpenOutput, Threads.Exit))
            {
                GameOverlay.Reload();
                waiting = false;
            }

            var foreground = MenuStartup.LauncherForeground;
            Runtime.Actions?.TrackFocus(window, waiting, headless, foreground);
            embeddedInput.Update(foreground);
            performance.Update(foreground);
            _UpdateCoop(waiting, headless);
            EventPump.RunUntil(Drained);
            awards?.Update(window, waiting, headless, foreground);
            if (!headless && !waiting && !exited.IsSet)
            {
                MenuStartup.UpdateTitle(window, Runtime.Coop?.Icon ?? Launcher.WindowIcon.LAUNCHER);
                _ApplyLayout(window);
                _PollInput(window, players);
            }
            else if (STORY != null) players.PollGuests();

            return exited.Wait(POLL_INTERVAL);
        }

        EventPump.RunUntil(Pump);
    }

    private static void _ApplyLayout(SDL_Window* window)
    {
        const string fallback = "[display] Cannot present Vulkan on the GamePad window. Using Side by Side.";
        _mode = TouchWindow.Apply(window, _mode, handheld: false, openGl: !Vulkan.Requested);
        if (!Vulkan.Requested || !TouchWindow.Visible || Vulkan.AttachWindow(TouchWindow.Window)) return;

        Log.Write(fallback);
        _mode = TouchWindow.Apply(window, ScreenMode.SideBySide, handheld: false, openGl: false);
    }

    private static bool _PollEvent(bool waiting, LocalPlayers players)
    {
        SDL_Event e;
        if (!SDL_PollEvent(&e)) return true;

        if (MenuStartup.ReturnToLauncher(in e)) { Threads.Exit(EXIT_OK); return true; }

        if (!waiting)
        {
            if (GameOverlay.Handle(e, out var released)) return false;

            players.MouseEvent(e);

            var shortcut = GameOverlay.Shortcut(e, released, players.MapFor(e));
            if (shortcut != SDL_Scancode.SDL_SCANCODE_UNKNOWN) _LayoutKey(shortcut, SDL_GetModState());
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
            case SDL_EventType.SDL_EVENT_GAMEPAD_ADDED:
                players.Add(e.gdevice.which);
                break;
            case SDL_EventType.SDL_EVENT_GAMEPAD_REMOVED:
                players.Remove(e.gdevice.which);
                break;
            case SDL_EventType.SDL_EVENT_GAMEPAD_REMAPPED:
                players.Refresh();
                break;
        }

        return false;
    }

    private static void _LayoutKey(SDL_Scancode code, SDL_Keymod modifiers)
    {
        if (code == SDL_Scancode.SDL_SCANCODE_F2) _expand = !_expand;
        if (code == SDL_Scancode.SDL_SCANCODE_F4 && TouchWindow.Swap(modifiers)) _expand = false;
        if (code != SDL_Scancode.SDL_SCANCODE_F3) return;

        var next = _mode.Next();
        if (_coopLayout.Active && next == ScreenMode.Single)
        {
            GameOverlay.AskSingle();
            return;
        }

        const string saveError = "[display] Cannot save the co-op layout.";
        if (_coopLayout.Active && !_coopLayout.Save(next)) Log.Write(saveError);
        _expand = false;
        _mode = next;
    }

    private static void _PollInput(SDL_Window* window, LocalPlayers players)
    {
        if (GameOverlay.TakePhotoRequest())
            GameOverlay.RequestPhoto(players.MapFor(default).Keyboard(SDL_Scancode.SDL_SCANCODE_F8));
        bool captured = GameOverlay.Capture(window, players.Pads, _mode, _Snapshot, static mode =>
        {
            _mode = mode;
            _expand = false;
        }, players.Profiles, _coopLayout.Active);
        _PhotoInput();
        players.PollExtras(captured);
        if (captured)
        {
            Misc.HostButtons = NO_INPUT;
            Misc.SetSticks(NO_INPUT, NO_INPUT, NO_INPUT, NO_INPUT);
            Misc.Touch = NO_INPUT;
            return;
        }

        const int firstPlayer = 0;
        uint buttonsDown = players.Read(firstPlayer, out var lx, out var ly, out var rx, out var ry);
        Misc.HostButtons = MenuStartup.FilterInitialButtons(buttonsDown, Combine(A, PLUS));
        Misc.SetSticks(lx, ly, rx, ry);
        if (players.BlockTouch()) { Misc.Touch = NO_INPUT; return; }

        float mx, my;
        var buttons = SDL_GetMouseState(&mx, &my);
        int ww, wh;
        var secondary = TouchWindow.HasMouse;
        if (secondary) window = TouchWindow.Window;
        SDL_GetWindowSize(window, &ww, &wh);
        Misc.Touch = SDL_GetMouseFocus() == window && HasAny((uint)buttons, LEFT_MOUSE)
            ? TouchAt(mx, my, ww, wh, secondary != TouchWindow.Swapped) : NO_INPUT;
    }

    private const uint STICK_BIT_UP = 0x01000000, STICK_BIT_DOWN = 0x02000000, STICK_BIT_LEFT = 0x04000000, STICK_BIT_RIGHT = 0x08000000;

    public static uint ButtonByName(string name) => name.ToUpperInvariant() switch
    {
        nameof(A) => A, nameof(B) => B, nameof(X) => X, nameof(Y) => Y, nameof(LEFT) => LEFT, nameof(RIGHT) => RIGHT, nameof(UP) => UP, nameof(DOWN) => DOWN,
        nameof(ZL) => ZL, nameof(ZR) => ZR, nameof(L) => L, nameof(R) => R, nameof(PLUS) or PLUS_KEY => PLUS, nameof(MINUS) or MINUS_KEY => MINUS,
        nameof(STICK_L) => STICK_L, nameof(STICK_R) => STICK_R,
        STICK_UP => STICK_BIT_UP, STICK_DOWN => STICK_BIT_DOWN, STICK_LEFT => STICK_BIT_LEFT, STICK_RIGHT => STICK_BIT_RIGHT,
        _ => throw new ArgumentException($"unknown button {name}"),
    };

    private static uint _ReadButtons(ControlMap map, bool keyboard, List<nint> pads, out float lx, out float ly, out float rx, out float ry)
    {
        lx = ly = rx = ry = NO_INPUT;
        if (!keyboard) return _ReadPads(map, pads, NO_INPUT, pads.Count, NO_INPUT, ref lx, ref ly, ref rx, ref ry);

        int count;
        var keys = SDL_GetKeyboardState(&count);
        var b = _KeyboardButtons(map, keys, count);
        if (GameOverlay.Key(keys, count, ControlId.MoveUp, map)) ly = FULL_AXIS;
        if (GameOverlay.Key(keys, count, ControlId.MoveDown, map)) ly = -FULL_AXIS;
        if (GameOverlay.Key(keys, count, ControlId.MoveLeft, map)) lx = -FULL_AXIS;
        if (GameOverlay.Key(keys, count, ControlId.MoveRight, map)) lx = FULL_AXIS;

        return _ReadPads(map, pads, NO_INPUT, pads.Count, b, ref lx, ref ly, ref rx, ref ry);
    }

    private static uint _ReadPads(ControlMap map, List<nint> pads, int start, int end, uint b, ref float lx, ref float ly, ref float rx, ref float ry)
    {
        const int halves = 2;
        if (start >= end) return b;

        var index = start + (end - start) / halves;
        b = _ReadPads(map, pads, start, index, b, ref lx, ref ly, ref rx, ref ry);
        var pad = (SDL_Gamepad*)pads[index];
        b = _PadButtons(map, pad, b);
        if (GameOverlay.Button(pad, ControlId.MoveUp, map)) ly = FULL_AXIS;
        if (GameOverlay.Button(pad, ControlId.MoveDown, map)) ly = -FULL_AXIS;
        if (GameOverlay.Button(pad, ControlId.MoveLeft, map)) lx = -FULL_AXIS;
        if (GameOverlay.Button(pad, ControlId.MoveRight, map)) lx = FULL_AXIS;

        float Axis(SDL_GamepadAxis a)
        {
            var v = SDL_GetGamepadAxis(pad, a) / AXIS_MAX;
            return MathF.Abs(v) < DEADZONE ? NO_INPUT : Math.Clamp(v, -FULL_AXIS, FULL_AXIS);
        }

        lx = lx != 0 ? lx : Axis(SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTX);
        ly = ly != 0 ? ly : -Axis(SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTY);
        rx = Axis(SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTX);
        ry = -Axis(SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTY);
        return _ReadPads(map, pads, index + 1, end, b, ref lx, ref ly, ref rx, ref ry);
    }

    private static uint _PadButtons(ControlMap map, SDL_Gamepad* pad, uint b)
    {
        bool G(ControlId id) => GameOverlay.Button(pad, id, map);
        if (G(ControlId.A) || G(ControlId.AltA)) b = Combine(b, A);
        if (G(ControlId.B) || G(ControlId.AltB)) b = Combine(b, B);
        if (G(ControlId.X)) b = Combine(b, X);
        if (G(ControlId.Y)) b = Combine(b, Y);
        if (G(ControlId.L)) b = Combine(b, L);
        if (G(ControlId.R)) b = Combine(b, R);
        if (G(ControlId.Start) || G(ControlId.AltStart)) b = Combine(b, PLUS);
        if (G(ControlId.Select)) b = Combine(b, MINUS);
        if (G(ControlId.Up)) b = Combine(b, UP);
        if (G(ControlId.Down)) b = Combine(b, DOWN);
        if (G(ControlId.Left)) b = Combine(b, LEFT);
        if (G(ControlId.Right)) b = Combine(b, RIGHT);
        return _PadExtras(map, pad, b);
    }

    private static uint _PadExtras(ControlMap map, SDL_Gamepad* pad, uint b)
    {
        bool G(ControlId id) => GameOverlay.Button(pad, id, map);
        if (G(ControlId.ZL)) b = Combine(b, ZL);
        if (G(ControlId.ZR)) b = Combine(b, ZR);
        if (G(ControlId.LeftStick)) b = Combine(b, STICK_L);
        if (G(ControlId.RightStick)) b = Combine(b, STICK_R);
        return b;
    }

    private static uint _KeyboardButtons(ControlMap map, SDLBool* keys, int count)
    {
        uint b = NO_INPUT;
        bool K(ControlId id) => GameOverlay.Key(keys, count, id, map);
        if (K(ControlId.A) || K(ControlId.AltA)) b = Combine(b, A);
        if (K(ControlId.B) || K(ControlId.AltB)) b = Combine(b, B);
        if (K(ControlId.X)) b = Combine(b, X);
        if (K(ControlId.Y)) b = Combine(b, Y);
        if (K(ControlId.L)) b = Combine(b, L);
        if (K(ControlId.R)) b = Combine(b, R);
        if (K(ControlId.Start) || K(ControlId.AltStart)) b = Combine(b, PLUS);
        if (K(ControlId.Select)) b = Combine(b, MINUS);
        if (K(ControlId.Up)) b = Combine(b, UP);
        if (K(ControlId.Down)) b = Combine(b, DOWN);
        if (K(ControlId.Left)) b = Combine(b, LEFT);
        if (K(ControlId.Right)) b = Combine(b, RIGHT);
        return _KeyboardExtras(map, keys, count, b);
    }

    private static uint _KeyboardExtras(ControlMap map, SDLBool* keys, int count, uint b)
    {
        bool K(ControlId id) => GameOverlay.Key(keys, count, id, map);
        if (K(ControlId.ZL)) b = Combine(b, ZL);
        if (K(ControlId.ZR)) b = Combine(b, ZR);
        if (K(ControlId.LeftStick)) b = Combine(b, STICK_L);
        if (K(ControlId.RightStick)) b = Combine(b, STICK_R);
        return b;
    }
}
