using System.IO.Pipes;
using System.Runtime.InteropServices;

namespace Boom.Launcher;

internal sealed class MenuPipe : IDisposable
{
    internal enum Notice : byte
    {
        Cancel, Title, Parked, Activate, Ready, Single, Inset, SideBySide, Windows, DualFullscreen,
        ToggleWindow, Windowed, Fullscreen, Joined, Separate,
        MouseCaptured = 227, MouseReleased, MouseKeyboard, MouseDisabled, MouseFocus, MouseHeld, MouseFailed,
        LinkBack = 234, LinkEnabled, LinkQuick, LinkLyric, LinkTier0, LinkTier1, LinkTier2, LinkTier3,
        LinkAccepted, LinkAbort, LinkRestore, LinkSplit,
        CoopSingle = 246, CoopInset, CoopSideBySide, CoopWindows, CoopDual,
        AskSingle, AskInset, AskSideBySide, AskWindows, AskDual
    }

    internal readonly record struct Request(ScreenMode Mode, bool Coop, bool Confirm)
    {
        internal Notice Signal => _First(Coop, Confirm) + (byte)Mode;
    }

    internal sealed class MouseCaption
    {
        private const int HINT_MS = 5000;
        private const string FORMAT = "{0}  |  {1}";
        private const string CAPTURED = "Mouse camera on (F1 menu / F7 release)", RELEASED = "Mouse released";
        private const string KEYBOARD = "Assign Keyboard in Controls", DISABLED = "Enable Mouse controls for the keyboard player";
        private const string FOCUS = "Click the TV window to capture the mouse", HELD = "Release mouse buttons and press F7";
        private const string FAILED = "Mouse capture failed. Check play.log";
        private long _until;
        private string? _hint;

        internal void Show(Notice notice, long now)
        {
            _hint = notice switch
            {
                Notice.MouseCaptured => CAPTURED,
                Notice.MouseReleased => RELEASED,
                Notice.MouseKeyboard => KEYBOARD,
                Notice.MouseDisabled => DISABLED,
                Notice.MouseFocus => FOCUS,
                Notice.MouseHeld => HELD,
                Notice.MouseFailed => FAILED,
                _ => null
            };
            _until = notice == Notice.MouseCaptured ? long.MaxValue : now + HINT_MS;
        }

        internal string Apply(string title, long now) =>
            _hint != null && now < _until ? string.Format(FORMAT, title, _hint) : title;
    }

    internal const string PARTNER = "BOOM_CONNECT_PARTNER", LYRIC = "rol", CRYSTAL = "sc";
    internal const Notice LAUNCHER_TO_GAME_MOUSE_TOGGLE = Notice.MouseCaptured;
    internal static bool LinkSignal(Notice notice) => notice is >= Notice.LinkBack and <= Notice.LinkSplit;
    internal static bool LinkRequest(Notice notice) => notice is >= Notice.LinkLyric and <= Notice.LinkTier3;
    internal const string SETTINGS = "BOOM_SETTINGS_SESSION";
    private const int RATE_BASE = (int)Notice.Separate + 1, MIN_RATE = 0, MAX_RATE = (int)Notice.MouseCaptured - RATE_BASE - 1;
    private const string RATE_TITLE = "{0} [{1} FPS]";
    internal static Notice Rate(int fps) => (Notice)(RATE_BASE + Math.Clamp(fps, MIN_RATE, MAX_RATE));
    internal static int? ReadRate(Notice notice) =>
        notice is > Notice.Separate and < Notice.MouseCaptured ? (int)notice - RATE_BASE : null;
    internal static string WithRate(string title, int fps) => string.Format(RATE_TITLE, title, fps);

    private const int LAUNCHER_TO_GAME_OPTIONS = RATE_BASE, RATES = 3, STATES = 2;
    private const int WIDE = RATES, HUB = WIDE * STATES, KNUCKLES = HUB * STATES, LIMIT = KNUCKLES * STATES;
    internal static Notice Options(LiveOptions options) => (Notice)(LAUNCHER_TO_GAME_OPTIONS +
        options.Rate / VideoOptions.STANDARD + (options.Wide ? WIDE : MIN_RATE) +
        (options.FasterHub != RunSpeed.Off ? HUB : MIN_RATE) + (options.KnucklesFix ? KNUCKLES : MIN_RATE));

    private const int MOVEMENT_BASE = LAUNCHER_TO_GAME_OPTIONS + LIMIT;
    internal static Notice Movement(LiveOptions options) =>
        (Notice)(MOVEMENT_BASE + (int)options.FasterHub * RunSpeeds.COUNT + (int)options.FasterStage);

    internal static LiveOptions? ReadOptions(Notice notice, LiveOptions? pending = null)
    {
        var movement = (int)notice - MOVEMENT_BASE;
        if (pending is { } initial && movement is >= 0 and < RunSpeeds.COUNT * RunSpeeds.COUNT)
            return initial with
            {
                FasterHub = (RunSpeed)(movement / RunSpeeds.COUNT),
                FasterStage = (RunSpeed)(movement % RunSpeeds.COUNT)
            };

        var value = (int)notice - LAUNCHER_TO_GAME_OPTIONS;
        if (value is < 0 or >= LIMIT) return null;

        bool Enabled(int offset) => value / offset % STATES != 0;
        return new(Enabled(WIDE), value % RATES * VideoOptions.STANDARD,
            Enabled(HUB) ? RunSpeed.X125 : RunSpeed.Off, Enabled(KNUCKLES));
    }

    internal static Notice Layout(ScreenMode mode) => Notice.Single + (byte)mode;
    internal static bool TryLayout(Notice notice, out ScreenMode mode)
    {
        mode = (ScreenMode)(notice - Notice.Single);
        return Enum.IsDefined(mode);
    }

    private static Notice _First(bool coop, bool confirm)
    {
        if (confirm) return Notice.AskSingle;

        return coop ? Notice.CoopSingle : Notice.Single;
    }

    internal static bool TryRequest(Notice notice, out Request request)
    {
        var confirm = notice >= Notice.AskSingle;
        var coop = notice >= Notice.CoopSingle;
        request = new((ScreenMode)(notice - _First(coop, confirm)), coop, confirm);
        return Enum.IsDefined(request.Mode);
    }

    private const int SINGLE_CLIENT = 1, NOTICE_BYTES = 1, SIGNAL_INDEX = 0, CONNECT_MS = 5000;
    private const string LOCAL = ".", MAC_SOCKET_PREFIX = "/tmp/CoreFxPipe_";
    internal static bool UseForLauncher => OperatingSystem.IsLinux() || OperatingSystem.IsMacOS();
    private static readonly PipeOptions OPTIONS = BitHelper.Combine(PipeOptions.Asynchronous, PipeOptions.CurrentUserOnly);
    private readonly PipeStream _pipe;
    private readonly Task _connection;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _reader;
    private readonly object _writeLock = new();
    private bool _cancelPending;
    private const Notice GAME_TO_LAUNCHER_PREVIEW = Notice.Activate;
    private const int PIXEL_BYTES = sizeof(uint);
    private MenuPreview? _preview;
    internal MenuPreview? TakePreview() => Interlocked.Exchange(ref _preview, null);

    private async Task _ReadPixels(uint[] pixels, CancellationToken token)
    {
        var bytes = new byte[pixels.Length * PIXEL_BYTES];
        await _pipe.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        MemoryMarshal.Cast<byte, uint>(bytes).CopyTo(pixels);
    }

    private MenuPipe(PipeStream pipe, Action<Notice> receive)
    {
        _pipe = pipe;
        _connection = pipe is NamedPipeServerStream server
            ? server.WaitForConnectionAsync(_stop.Token) : Task.CompletedTask;
        _reader = _Read(receive);
    }

    private static string _PipeName(string name)
    {
        if (!OperatingSystem.IsMacOS()) return name;

        if (string.IsNullOrWhiteSpace(name) || Path.GetFileName(name) != name) throw new ArgumentException(nameof(name));

        return MAC_SOCKET_PREFIX + name;
    }

    public static MenuPipe Listen(string name, Action<Notice> receive) =>
        new(new NamedPipeServerStream(_PipeName(name), PipeDirection.InOut, SINGLE_CLIENT, PipeTransmissionMode.Byte, OPTIONS), receive);

    public static MenuPipe Connect(string name, Action<Notice> receive)
    {
        var client = new NamedPipeClientStream(LOCAL, _PipeName(name), PipeDirection.InOut, OPTIONS);
        try
        {
            client.Connect(CONNECT_MS);
            return new(client, receive);
        }
        catch { client.Dispose(); throw; }
    }

    private async Task _Read(Action<Notice> receive)
    {
        var buffer = new byte[NOTICE_BYTES];
        try
        {
            await _connection.ConfigureAwait(false);
            lock (_writeLock)
            {
                if (_cancelPending) _pipe.WriteByte((byte)Notice.Cancel);
            }

            const long next = 1, stride = 1;
            await Enumerable.InfiniteSequence(next, stride).ToAsyncEnumerable().FirstAsync(async (_, token) =>
            {
                if (await _pipe.ReadAsync(buffer, token).ConfigureAwait(false) != NOTICE_BYTES) return true;

                var notice = (Notice)buffer[SIGNAL_INDEX];
                if (notice == Notice.Cancel) return true;

                if (notice == GAME_TO_LAUNCHER_PREVIEW && _pipe is NamedPipeServerStream)
                {
                    await _pipe.ReadExactlyAsync(buffer, token).ConfigureAwait(false);
                    var preview = new MenuPreview(buffer[SIGNAL_INDEX]);
                    await _ReadPixels(preview.Main, token).ConfigureAwait(false);
                    await _ReadPixels(preview.Pad, token).ConfigureAwait(false);
                    Interlocked.Exchange(ref _preview, preview);
                }
                else receive(notice);
                return false;
            }, _stop.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        catch (ObjectDisposedException) { }
        finally
        {
            if (!_stop.IsCancellationRequested) receive(Notice.Cancel);
        }
    }

    private void _WritePreview(MenuPreview? preview)
    {
        if (preview == null) return;

        _pipe.WriteByte((byte)GAME_TO_LAUNCHER_PREVIEW);
        _pipe.WriteByte(preview.Format);
        _pipe.Write(MemoryMarshal.AsBytes(preview.Main.AsSpan()));
        _pipe.Write(MemoryMarshal.AsBytes(preview.Pad.AsSpan()));
    }

    public bool Send(Notice notice, MenuPreview? preview = null)
    {
        try
        {
            lock (_writeLock)
            {
                if (_connection.IsCompletedSuccessfully)
                {
                    _WritePreview(preview);
                    _pipe.WriteByte((byte)notice);
                }
                else if (notice == Notice.Cancel) _cancelPending = true;
                else return false;
            }

            return true;
        }
        catch (IOException) { return false; }
        catch (InvalidOperationException) { return false; }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _pipe.Dispose();
        _reader.GetAwaiter().GetResult();
        _stop.Dispose();
    }
}
