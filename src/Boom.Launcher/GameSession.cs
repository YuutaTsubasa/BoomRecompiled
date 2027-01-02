using System.Diagnostics;

namespace Boom.Launcher;

internal sealed class GameSession : IDisposable
{
    private const int POLL_ONLY = 0;
    private const string SIGNAL_PREFIX = "Boom-Menu-", GUID_FORMAT = "N", CANCEL_SUFFIX = "";
    private const string TITLE_SUFFIX = "-title", READY_SUFFIX = "-ready", PARKED_SUFFIX = "-parked";
    private const string ACTIVATE_SUFFIX = "-activate", PARENT_HANDLE = "BOOM_LAUNCHER_HWND";
    private const string CANCEL_OPTION = "--cancel-event";
    private const int SHUTDOWN_TIMEOUT_MS = 3000;

    private readonly EventWaitHandle _cancel, _title, _ready, _parked, _activate, _fullscreen;
    private readonly MenuPipe _pipe;
    private readonly System.Collections.Concurrent.ConcurrentQueue<MenuPipe.Notice> _link = new();
    internal bool SendLink(MenuPipe.Notice notice) => _pipe.Send(notice);
    internal bool ReadLink(out MenuPipe.Notice notice) => _link.TryDequeue(out notice);
    private volatile MenuPipe.Notice _request;
    private int _toggles;
    private volatile bool _separate;
    private const int NO_SAMPLE = -1;
    private int _fps = NO_SAMPLE;
    private int _mouse = NO_SAMPLE;
    private int _lan = NO_SAMPLE;

    internal MenuPipe.Notice? TakeLan()
    {
        var signal = Interlocked.Exchange(ref _lan, NO_SAMPLE);
        return signal == NO_SAMPLE ? null : (MenuPipe.Notice)signal;
    }

    internal void UpdateMouse(MenuPipe.MouseCaption caption)
    {
        var notice = Interlocked.Exchange(ref _mouse, NO_SAMPLE);
        if (notice == NO_SAMPLE) return;

        caption.Show((MenuPipe.Notice)notice, Environment.TickCount64);
    }

    internal int TakeRate() => Interlocked.Exchange(ref _fps, NO_SAMPLE);
    internal bool MoveCamera(CameraMove move, CameraDelta delta) => _pipe.Send(MenuPipe.Camera(move), flight: delta);
    internal void TakePhoto() => _pipe.Send(MenuPipe.LAUNCHER_TO_GAME_PHOTO);
    internal void ToggleMouse() => _pipe.Send(MenuPipe.LAUNCHER_TO_GAME_MOUSE_TOGGLE);
    internal bool Separate => _separate;
    private const int NO_TOGGLES = 0, TOGGLE_PAIR = 2;
    internal bool TakeToggle() => Interlocked.Exchange(ref _toggles, NO_TOGGLES) % TOGGLE_PAIR != NO_TOGGLES;
    internal void WindowMode(bool fullscreen)
    {
        if (!MenuPipe.UseForLauncher) return;

        _pipe.Send(fullscreen ? MenuPipe.Notice.Fullscreen : MenuPipe.Notice.Windowed);
    }
    internal WindowIcon? TakeIcon() => _pipe.TakeIcon();
    internal MenuPreview? TakePreview() => _pipe.TakePreview();
    internal bool SettingsRequested(out MenuPipe.Request request) => MenuPipe.TryRequest(_request, out request);
    internal void Resume(ScreenMode mode, LiveOptions options)
    {
        _request = MenuPipe.Notice.Cancel;
        if (_pipe.Send(MenuPipe.Options(options)) && _pipe.Send(MenuPipe.Movement(options)) &&
            _pipe.Send(MenuPipe.Layout(mode))) return;

        Cancel();
    }

    private readonly PreloadFiles? _snapshot;
    private readonly long _started = Environment.TickCount64;
    private bool _activated;
    public Process Process { get; }
    public bool Playing => _ready.WaitOne(POLL_ONLY);
    public bool Fullscreen => _fullscreen.WaitOne(POLL_ONLY);
    public bool AtTitle => _title.WaitOne(POLL_ONLY);
    public bool Parked => _parked.WaitOne(POLL_ONLY);
    public bool Expired => Process.HasExited || !Parked && Environment.TickCount64 - _started > MenuPipe.StartupTimeoutMs;
    public bool NeedsActivation => _snapshot != null && !_activated;
    internal bool Lan { get; }

    public GameSession(nint parent, ProcessStartInfo info, Game? game = null, GameFiles? files = null)
    {
        if (OperatingSystem.IsIOS()) throw new PlatformNotSupportedException();

        Lan = info.Environment.ContainsKey(Wiiu.LanRoom.HOST) || info.Environment.ContainsKey(Wiiu.LanRoom.JOIN);
        var name = SIGNAL_PREFIX + Guid.NewGuid().ToString(GUID_FORMAT);
        EventWaitHandle Signal(string suffix) => new(false, EventResetMode.ManualReset,
            MenuPipe.UseForLauncher ? null : name + suffix);
        _cancel = Signal(CANCEL_SUFFIX);
        _title = Signal(TITLE_SUFFIX);
        _ready = Signal(READY_SUFFIX);
        _parked = Signal(PARKED_SUFFIX);
        _activate = Signal(ACTIVATE_SUFFIX);
        _fullscreen = Signal(ScreenLayout.FULLSCREEN_SUFFIX);
        try
        {
            _pipe = MenuPipe.Listen(name, _Receive);
            info.Environment[MenuPipe.SETTINGS] = name;
            info.Environment[MenuPreview.SETTING] = MenuPreview.VERSION;
            info.Environment[MenuPreview.PHOTO_SETTING] = MenuPreview.VERSION;
            info.Environment[WindowIcon.SETTING] = MenuPreview.VERSION;
            if (!MenuPipe.UseForLauncher) info.Environment[PARENT_HANDLE] = parent.ToString();
            info.ArgumentList.Add(CANCEL_OPTION);
            info.ArgumentList.Add(name);
            if (game != null && files != null) _snapshot = new PreloadFiles(info, game, files, name);
            Process = Process.Start(info) ?? throw new InvalidOperationException("Could not start the game.");
            if (Lan) info.Environment.Remove(Wiiu.LanRoom.JOIN);
        }
        catch { Dispose(); throw; }
    }

    private void _Receive(MenuPipe.Notice signal)
    {
        if (Lan && signal is MenuPipe.Notice.LanCopied or MenuPipe.Notice.LanConnected)
        {
            Interlocked.Exchange(ref _lan, (int)signal);
            return;
        }

        if (signal is >= MenuPipe.Notice.MouseCaptured and <= MenuPipe.Notice.MouseFailed)
        {
            Interlocked.Exchange(ref _mouse, (int)signal);
            return;
        }

        if (MenuPipe.ReadRate(signal) is int fps)
        {
            Interlocked.Exchange(ref _fps, fps);
            return;
        }

        if (MenuPipe.LinkSignal(signal)) _link.Enqueue(signal);
        if (MenuPipe.TryRequest(signal, out _)) _request = signal;
        switch (signal)
        {
            case MenuPipe.Notice.ToggleWindow: Interlocked.Increment(ref _toggles); break;
            case MenuPipe.Notice.Separate: _separate = true; break;
            case MenuPipe.Notice.Joined: _separate = false; break;
            case MenuPipe.Notice.Ready: _ready.Set(); break;
            case MenuPipe.Notice.Parked: _parked.Set(); break;
            case MenuPipe.Notice.Title: _title.Set(); break;
        }
    }

    public bool Activate()
    {
        try
        {
            if (!Parked || Process.HasExited || !_snapshot!.Publish()) return false;

            if (MenuPipe.UseForLauncher && !_pipe.Send(MenuPipe.Notice.Activate)) return false;

            _activated = true;
            if (!MenuPipe.UseForLauncher) _activate.Set();
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    public void Cancel()
    {
        if (!MenuPipe.UseForLauncher) _cancel.Set();
        else _pipe.Send(MenuPipe.Notice.Cancel);
    }

    internal void Terminate()
    {
        if (OperatingSystem.IsIOS()) throw new PlatformNotSupportedException();

        Process.Kill();
        Process.WaitForExit();
    }

    private void _StopProcess()
    {
        if (OperatingSystem.IsIOS() || Process.HasExited) return;

        Cancel();
        if (!NeedsActivation && Process.WaitForExit(SHUTDOWN_TIMEOUT_MS)) return;

        try { Process.Kill(); }
        catch (InvalidOperationException) when (Process.HasExited) { }

        Process.WaitForExit();
    }

    public void Dispose()
    {
        if (Process != null)
        {
            _StopProcess();
            Process.Dispose();
        }

        _pipe?.Dispose();
        _snapshot?.CleanUp(_activated);
        _fullscreen.Dispose();
        _activate.Dispose();
        _parked.Dispose();
        _ready.Dispose();
        _title.Dispose();
        _cancel.Dispose();
    }
}

internal sealed class Preloads(nint parent, Func<Game, GameFiles, ProcessStartInfo> start, bool disabled) : IDisposable
{
    private const int INITIAL_DELAY_MS = 400, POLL_INTERVAL_MS = 100, MISSING_SESSION = -1;

    private readonly GameSession?[] _games = new GameSession?[Game.All.Length];
    private readonly bool[] _failed = new bool[Game.All.Length];
    private long _next = Environment.TickCount64 + INITIAL_DELAY_MS;

    public void Update(GameFiles?[] files, int selected)
    {
        if (disabled || Environment.TickCount64 < _next) return;

        _next = Environment.TickCount64 + POLL_INTERVAL_MS;
        if (Game.Indices.Any(_IsStarting)) return;

        var next = Game.Indices.Select(offset => (selected + offset) % _games.Length)
            .FirstOrDefault(i => !_failed[i] && _games[i] == null && files[i] != null, MISSING_SESSION);
        if (next < 0) return;

        var game = Game.All[next];
        var image = files[next]!;
        try { _games[next] = new GameSession(parent, start(game, image), game, image); }
        catch (Exception) { _failed[next] = true; }
    }

    private bool _IsStarting(int i)
    {
        if (_games[i] is not { } session) return false;

        if (!session.Expired) return !session.Parked;

        Reset(i);
        _failed[i] = true;
        return false;
    }

    public GameSession? Take(int index)
    {
        var session = _games[index];
        _games[index] = null;
        Array.ForEach(Game.Indices, i =>
        {
            if (_games[i] is { Parked: false }) Reset(i);
        });
        if (session is { Expired: true }) { session.Dispose(); return null; }

        return session;
    }

    public void Reset(int i)
    {
        _games[i]?.Dispose();
        _games[i] = null;
        _failed[i] = false;
    }

    public void Dispose()
    {
        Array.ForEach(Game.Indices, Reset);
    }
}
