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

    private static bool _NeedsWindow => MenuStartup.Waiting || LanSession.Requested;

    private static void _Run(ManualResetEventSlim exited, bool headless)
    {
        if (!SDL_Init(Combine(Combine(SDL_InitFlags.SDL_INIT_VIDEO, SDL_InitFlags.SDL_INIT_GAMEPAD), SDL_InitFlags.SDL_INIT_AUDIO)))
        {
            if (Vulkan.Requested) { _VulkanFailure(SDL_GetError()); return; }

            Log.Write(string.Format(INIT_ERROR, SDL_GetError()));
            GpuThread.StartWithout();
            if (_NeedsWindow) Threads.Exit(DISPLAY_ERROR);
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
            if (_NeedsWindow) Threads.Exit(DISPLAY_ERROR);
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
        using var session = STORY?.Session;
        var deadline = SDL_GetTicks() + WINDOW_TIMEOUT + LanProbe.StartupAllowance;
        bool Drained() => _PollEvent(waiting, players);

        bool Pump()
        {
            if (exited.IsSet) return true;

            if ((waiting || session != null) && GpuThread.Failed)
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
            if (!waiting && !exited.IsSet) _UpdateWindow(window, players, session, headless);

            return exited.Wait(POLL_INTERVAL);
        }

        EventPump.RunUntil(Pump);
    }

    private static void _UpdateWindow(SDL_Window* window, LocalPlayers players, LanSession? session, bool headless)
    {
        if (session != null) _UpdateSession(window, session);
        if (headless) return;

        if (session == null) _UpdateTitle(window);
        _ApplyLayout(window);
        _PollInput(window, players);
    }

    private static bool? _liveTitle;

    private static void _UpdateSession(SDL_Window* window, LanSession session)
    {
        const string copied = "[lan] Invitation copied. Waiting for P2.";
        const string connected = "[lan] Connected.";
        const string failed = "[lan] Could not copy invitation.";
        const string host = "P1", guest = "P2", waiting = "Connecting", ready = "Live";
        const string invited = "Invitation copied | Waiting for P2";
        const string caption = "{0} [LAN {1} | {2}]";
        if (session.TakeInvitation() is { } invitation)
        {
            if (!SDL_SetClipboardText(invitation))
            {
                Log.Write(failed);
                Threads.Exit(LanRoom.FAILURE);
                return;
            }

            Log.Write(copied);
            SDL_SetWindowTitle(window, string.Format(caption, WINDOW_NAME, host, invited));
            _liveTitle = false;
            MenuStartup.Settings?.Send(Launcher.MenuPipe.Notice.LanCopied);
        }

        var active = STORY!.Live!.Active;
        if (_liveTitle == active) return;

        if (active)
        {
            Log.Write(connected);
            MenuStartup.Settings?.Send(Launcher.MenuPipe.Notice.LanConnected);
        }

        SDL_SetWindowTitle(window, string.Format(caption, WINDOW_NAME, session.Hosting ? host : guest,
            active ? ready : waiting));
        _liveTitle = active;
    }

    private static void _UpdateTitle(SDL_Window* window)
    {
        const string host = "P1", guest = "P2", controlling = "LIVE", scripted = "SCRIPT";
        const string caption = "{0} [LAN {1} | {2}]";
        if (STORY?.Live is not { } live)
        {
            MenuStartup.UpdateTitle(window, Runtime.Coop?.Icon ?? Launcher.WindowIcon.LAUNCHER);
            return;
        }

        var active = live.Active;
        if (_liveTitle == active) return;

        var seat = GameLaunch.Arguments.Contains(LanProbe.JOIN) ? guest : host;
        SDL_SetWindowTitle(window, string.Format(caption, WINDOW_NAME, seat, active ? controlling : scripted));
        _liveTitle = active;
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

        if (!waiting && LanSession.Requested) _LanShortcut(e);
        if (!waiting && STORY?.Live == null)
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

    private static void _LanShortcut(SDL_Event e)
    {
        if ((SDL_EventType)e.type != SDL_EventType.SDL_EVENT_KEY_DOWN || e.key.repeat) return;

        var key = e.key.scancode;
        if (key == SDL_Scancode.SDL_SCANCODE_ESCAPE && STORY?.Live?.Active == false) Threads.Exit(EXIT_OK);
        if (key == SDL_Scancode.SDL_SCANCODE_F2) _expand = !_expand;
        if (key != SDL_Scancode.SDL_SCANCODE_F3) return;

        _mode = _mode.Next();
        _expand = false;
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

    private static void _PollLive(SDL_Window* window, LocalPlayers players, LanLive live)
    {
        const int primary = 0;
        RemotePad? pad = null;
        if (live.Active && (MenuStartup.Embedded ? MenuStartup.ChildFocused : SDL_GetKeyboardFocus() == window))
        {
            var buttons = players.Read(primary, out var lx, out var ly, out var rx, out var ry);
            if (LanSession.Requested) buttons = MenuStartup.FilterInitialButtons(buttons, Combine(A, PLUS));
            pad = new(buttons, lx, ly, rx, ry);
        }

        live.Poll(pad, Environment.TickCount64);
    }

    private static void _PollInput(SDL_Window* window, LocalPlayers players)
    {
        if (STORY?.Live is { } live)
        {
            _PollLive(window, players, live);
            return;
        }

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
}
