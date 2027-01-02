using System.Buffers.Binary;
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
        AskSingle, AskInset, AskSideBySide, AskWindows, AskDual,
        LanCopied = Windowed, LanConnected = Fullscreen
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
    internal CameraDelta Flight { get; private set; }
    private const int CAMERA_BASE = 128;
    internal static Notice Camera(CameraMove move) => (Notice)(CAMERA_BASE + (int)move);
    internal static bool CameraCommand(Notice notice) =>
        (int)notice is > CAMERA_BASE and <= CAMERA_BASE + (int)CameraMove.Reset;
    internal static CameraMove Movement(Notice notice) => (CameraMove)((int)notice - CAMERA_BASE);

    internal const Notice LAUNCHER_TO_GAME_PHOTO = Notice.MouseReleased;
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
    private const int NATIVE_BASE = MOVEMENT_BASE + RunSpeeds.COUNT * RunSpeeds.COUNT;
    internal static Notice Options(LiveOptions options) => (Notice)((options.Native60 ? NATIVE_BASE : LAUNCHER_TO_GAME_OPTIONS) +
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

        var native60 = (int)notice >= NATIVE_BASE;
        var value = (int)notice - (native60 ? NATIVE_BASE : LAUNCHER_TO_GAME_OPTIONS);
        if (value is < 0 or >= LIMIT) return null;

        bool Enabled(int offset) => value / offset % STATES != 0;
        return new(Enabled(WIDE), value % RATES * VideoOptions.STANDARD,
            Enabled(HUB) ? RunSpeed.X125 : RunSpeed.Off, Enabled(KNUCKLES), Native60: native60);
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
    private const int DUAL_CORE = 2, DEFAULT_STARTUP_MS = 45000;
    private const uint LOW_END_GRACE_MS = 240000, NO_GRACE_MS = 0;
    internal static readonly uint STARTUP_GRACE_MS =
        StartupGrace(OperatingSystem.IsLinux() && !OperatingSystem.IsAndroid(), Environment.ProcessorCount);
    internal static uint StartupGrace(bool desktopLinux, int processors) =>
        desktopLinux && processors <= DUAL_CORE ? LOW_END_GRACE_MS : NO_GRACE_MS;
    internal static long StartupTimeoutMs => DEFAULT_STARTUP_MS + STARTUP_GRACE_MS;
    internal static bool UseForLauncher => OperatingSystem.IsLinux() || OperatingSystem.IsMacOS();
    private static readonly PipeOptions OPTIONS = BitHelper.Combine(PipeOptions.Asynchronous, PipeOptions.CurrentUserOnly);
    private readonly PipeStream _pipe;
    private readonly Task _connection;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _reader;
    private readonly object _writeLock = new();
    private bool _cancelPending;
    private const Notice GAME_TO_LAUNCHER_PREVIEW = Notice.Activate;
    private const byte PHOTO_TV = 3, NO_FLAGS = 0, OPEN_PHOTO = 1, CLEAN_FRAME = 2, MOVE_CAMERA = 4;
    private const byte BOTH = OPEN_PHOTO + CLEAN_FRAME, MAX_FLAGS = BOTH + MOVE_CAMERA;
    private const int HEIGHT_OFFSET = sizeof(ushort), VIEW_OFFSET = HEIGHT_OFFSET + sizeof(ushort);
    private const int FLAGS_OFFSET = VIEW_OFFSET + sizeof(ushort);
    private const int HEADER_BYTES = FLAGS_OFFSET + sizeof(byte), PIXEL_BYTES = sizeof(uint), CHUNK_BYTES = 65536;
    private const string BAD_PHOTO = "Invalid photo preview.";
    private readonly byte[] _chunk = new byte[CHUNK_BYTES];
    private const byte ICON = 4;
    private WindowIcon? _icon;
    internal WindowIcon? TakeIcon() => Interlocked.Exchange(ref _icon, null);

    private MenuPreview? _preview;
    internal MenuPreview? TakePreview() => Interlocked.Exchange(ref _preview, null);

    private async Task _ReadPixels(uint[] pixels, CancellationToken token)
    {
        const int first = 0;
        var length = checked(pixels.Length * PIXEL_BYTES);
        await Enumerable.InfiniteSequence(first, CHUNK_BYTES).ToAsyncEnumerable().FirstAsync(async (offset, cancellation) =>
        {
            var count = Math.Min(length - offset, CHUNK_BYTES);
            var chunk = _chunk.AsMemory(first, count);
            await _pipe.ReadExactlyAsync(chunk, cancellation).ConfigureAwait(false);
            chunk.Span.CopyTo(MemoryMarshal.AsBytes(pixels.AsSpan())[offset..]);
            return offset + count == length;
        }, token).ConfigureAwait(false);
    }

    private async Task<MenuPreview> _ReadPreview(byte format, CancellationToken token)
    {
        var preview = new MenuPreview(format == PHOTO_TV ? MenuPreview.TV : format);
        await _ReadPixels(preview.Main, token).ConfigureAwait(false);
        await _ReadPixels(preview.Pad, token).ConfigureAwait(false);
        if (format != PHOTO_TV) return preview;

        var header = new byte[HEADER_BYTES];
        await _pipe.ReadExactlyAsync(header, token).ConfigureAwait(false);
        var width = BinaryPrimitives.ReadUInt16LittleEndian(header);
        var height = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(HEIGHT_OFFSET));
        var viewWidth = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(VIEW_OFFSET));
        var flags = header[FLAGS_OFFSET];
        if (!PhotoFrame.Valid(width, height) || flags > MAX_FLAGS) throw new IOException(BAD_PHOTO);

        var pixels = new uint[width * height];
        await _ReadPixels(pixels, token).ConfigureAwait(false);
        preview.CanMove = flags >= MOVE_CAMERA;
        if (preview.CanMove) flags -= MOVE_CAMERA;
        var clean = flags is CLEAN_FRAME or BOTH ? new uint[pixels.Length] : null;
        if (clean != null) await _ReadPixels(clean, token).ConfigureAwait(false);

        preview.Photo = new(width, height, pixels, clean, viewWidth);
        preview.OpenPhoto = flags is OPEN_PHOTO or BOTH;
        return preview;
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

                if (await _ReadPayload(notice, buffer, token).ConfigureAwait(false)) receive(notice);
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

    private async Task<bool> _ReadPayload(Notice notice, byte[] buffer, CancellationToken token)
    {
        if (notice == GAME_TO_LAUNCHER_PREVIEW && _pipe is NamedPipeServerStream)
        {
            await _pipe.ReadExactlyAsync(buffer, token).ConfigureAwait(false);
            if (buffer[SIGNAL_INDEX] == ICON)
            {
                var icon = new WindowIcon();
                await _ReadPixels(icon.Pixels, token).ConfigureAwait(false);
                Interlocked.Exchange(ref _icon, icon);
            }
            else
            {
                var preview = await _ReadPreview(buffer[SIGNAL_INDEX], token).ConfigureAwait(false);
                Interlocked.Exchange(ref _preview, preview);
            }

            return false;
        }

        if (notice == Camera(CameraMove.Fly) && _pipe is NamedPipeClientStream)
        {
            var packet = new byte[CameraDelta.SIZE];
            await _pipe.ReadExactlyAsync(packet, token).ConfigureAwait(false);
            Flight = CameraDelta.Decode(packet);
        }

        return true;
    }

    private void _WritePixels(uint[] pixels)
    {
        const int first = 0, chunk = CHUNK_BYTES / PIXEL_BYTES;
        Enumerable.InfiniteSequence(first, chunk).First(offset =>
        {
            var count = Math.Min(pixels.Length - offset, chunk);
            _pipe.Write(MemoryMarshal.AsBytes(pixels.AsSpan(offset, count)));
            return offset + count == pixels.Length;
        });
    }

    private void _WritePreview(MenuPreview? preview)
    {
        if (preview == null) return;

        var photo = preview.Photo;
        if (photo != null && preview.Format != MenuPreview.TV) throw new IOException(BAD_PHOTO);

        _pipe.WriteByte((byte)GAME_TO_LAUNCHER_PREVIEW);
        _pipe.WriteByte(photo == null ? preview.Format : PHOTO_TV);
        _WritePixels(preview.Main);
        _WritePixels(preview.Pad);
        if (photo == null) return;

        Span<byte> header = stackalloc byte[HEADER_BYTES];
        BinaryPrimitives.WriteUInt16LittleEndian(header, (ushort)photo.Width);
        BinaryPrimitives.WriteUInt16LittleEndian(header[HEIGHT_OFFSET..], (ushort)photo.Height);
        BinaryPrimitives.WriteUInt16LittleEndian(header[VIEW_OFFSET..], (ushort)photo.ViewWidth);
        header[FLAGS_OFFSET] = preview.OpenPhoto ? OPEN_PHOTO : NO_FLAGS;
        if (photo.Clean != null) header[FLAGS_OFFSET] += CLEAN_FRAME;

        if (preview.CanMove) header[FLAGS_OFFSET] += MOVE_CAMERA;
        _pipe.Write(header);
        _WritePixels(photo.Pixels);
        if (photo.Clean == null) return;

        _WritePixels(photo.Clean);
    }

    private void _WriteNotice(Notice notice, CameraDelta flight)
    {
        _pipe.WriteByte((byte)notice);
        if (notice != Camera(CameraMove.Fly) || _pipe is not NamedPipeServerStream) return;

        _pipe.Write(flight.Encode());
    }

    internal bool SendIcon(WindowIcon icon) => _Send(GAME_TO_LAUNCHER_PREVIEW, null, default, icon);

    public bool Send(Notice notice, MenuPreview? preview = null, CameraDelta flight = default) =>
        _Send(notice, preview, flight, null);

    private void _WriteMessage(Notice notice, MenuPreview? preview, CameraDelta flight, WindowIcon? icon)
    {
        if (icon != null)
        {
            _pipe.WriteByte((byte)GAME_TO_LAUNCHER_PREVIEW);
            _pipe.WriteByte(ICON);
            _WritePixels(icon.Pixels);
            return;
        }

        _WritePreview(preview);
        _WriteNotice(notice, flight);
    }

    private bool _Send(Notice notice, MenuPreview? preview, CameraDelta flight, WindowIcon? icon)
    {
        try
        {
            lock (_writeLock)
            {
                if (_connection.IsCompletedSuccessfully) _WriteMessage(notice, preview, flight, icon);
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
