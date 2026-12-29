using static BitHelper;
using Boom.Ctr.Gpu;
using Boom.Formats.Ctr;

namespace Boom.Ctr;

public sealed class Hid() : Service(PORT)
{
    private const string PORT = "hid:USER";
    private const int SHARED_BYTES = 0x2B0;
    private const string SHARED_NAME = "HID shared";
    private const int EVENT_COUNT = 5;
    private const int ACTIVE = 1;
    private const string EVENT_NAME = "HID event {0}";
    private const int DEAD_ZONE = 40;
    private const int RIGHT_BIT = 28;
    private const int LEFT_BIT = 29;
    private const int UP_BIT = 30;
    private const int DOWN_BIT = 31;
    private const int AXIS_MAX = 156;
    private const int GET_HANDLES = 0x000A;
    private const int RELEASED = 0;
    private const int ENABLE_ACCELEROMETER = 0x0011;
    private const int DISABLE_ACCELEROMETER = 0x0012;
    private const int ENABLE_GYRO = 0x0013;
    private const int DISABLE_GYRO = 0x0014;
    private const int GET_GYRO_SCALE = 0x0015;
    private const float GYRO_SCALE = 14.375f;
    private const int GET_GYRO_CALIBRATION = 0x0016;
    private const int GET_VOLUME = 0x0017;
    private const int MAX_VOLUME = 0x3F;
    private const int SAMPLE_COUNT = 8;
    private const int LAST_TIME = 0x08;
    private const int TIME = 0x00;
    private const int ENTRY_INDEX = 0x10;
    private const int BUTTON_STATE = 0x1C;
    private const int PAD_ENTRIES = 0x28;
    private const int WORD_BYTES = 4;
    private const int X_OFFSET = 12;
    private const int Y_OFFSET = 14;
    private const int TOUCH_OFFSET = 0xA8;
    private const int TOUCH_ENTRIES = 0x20;
    private const int SAMPLE_BYTES = 2;
    private const uint PRESSED = 1u;
    private const uint IDLE = 0u;
    public static readonly Hid INSTANCE = new();
    public readonly KSharedMemory Shared = new() { Size = SHARED_BYTES, Name = SHARED_NAME };
    private readonly KEvent[] _events = Enumerable.Range(0, EVENT_COUNT).Select(i => new KEvent(ACTIVE) { Name = string.Format(EVENT_NAME, i) }).ToArray();
    public static volatile uint Keys, Scripted;
    public static volatile short CircleX, CircleY;
    public static uint Buttons
    {
        get
        {
            var b = Combine(Keys, Scripted);
            if (CircleX > DEAD_ZONE) b = Combine(b, Flag(RIGHT_BIT));
            if (CircleX < -DEAD_ZONE) b = Combine(b, Flag(LEFT_BIT));
            if (CircleY > DEAD_ZONE) b = Combine(b, Flag(UP_BIT));
            if (CircleY < -DEAD_ZONE) b = Combine(b, Flag(DOWN_BIT));
            return b;
        }
    }

    public static void SetCircle(float x, float y)
    {
        CircleX = (short)Math.Clamp(x * AXIS_MAX, -AXIS_MAX, AXIS_MAX);
        CircleY = (short)Math.Clamp(y * AXIS_MAX, -AXIS_MAX, AXIS_MAX);
    }
    public static volatile bool Touching;
    public static volatile ushort TouchX, TouchY;
    internal static volatile float SlingAxis = SlingshotDrag.DISABLED;
    private SlingshotDrag _sling;
    private uint _previous;
    private int _index;

    public override void Handle(IpcRequest r)
    {
        switch (r.Command)
        {
            case GET_HANDLES: r.Reply(RELEASED, null, [Kernel.Add(Shared), .. _events.Select(Kernel.Add)]); break;
            case ENABLE_ACCELEROMETER or DISABLE_ACCELEROMETER or ENABLE_GYRO or DISABLE_GYRO: r.Ok(); break;
            case GET_GYRO_SCALE: r.Ok(BitConverter.SingleToUInt32Bits(GYRO_SCALE)); break;
            case GET_GYRO_CALIBRATION: r.Ok(); break;
            case GET_VOLUME: r.Ok(MAX_VOLUME); break;
            default: Unknown(r); break;
        }
    }

    public void Update()
    {
        var b = Shared.Address;
        if (b == 0) return;

        var tick = Kernel.Ticks;
        var held = MovieSkip.Current.Filter(Buttons, ScreenComposition.PlayingMovie);
        _index = (_index + 1) % SAMPLE_COUNT;

        M.W64(b + LAST_TIME, M.R64(b));
        M.W64(b + TIME, tick);
        M.W32(b + ENTRY_INDEX, (uint)_index);
        M.W32(b + BUTTON_STATE, held);
        const int padStride = 16, releasedOffset = 8, touchStride = 8;
        var e = b + PAD_ENTRIES + (uint)_index * padStride;
        M.W32(e, held);
        M.W32(e + WORD_BYTES, Without(held, _previous));
        M.W32(e + releasedOffset, Without(_previous, held));
        M.W16(e + X_OFFSET, (ushort)CircleX);
        M.W16(e + Y_OFFSET, (ushort)CircleY);
        _previous = held;

        var t = b + TOUCH_OFFSET;
        M.W64(t + LAST_TIME, M.R64(t));
        M.W64(t, tick);
        M.W32(t + ENTRY_INDEX, (uint)_index);
        var te = t + TOUCH_ENTRIES + (uint)_index * touchStride;
        bool direct = Touching;
        bool drag = _sling.Sample(SlingAxis, !direct && ScreenComposition.SlingshotActive, out var x, out var y);
        if (!drag) x = y = (ushort)RELEASED;
        M.W16(te, direct ? TouchX : x);
        M.W16(te + SAMPLE_BYTES, direct ? TouchY : y);
        M.W32(te + WORD_BYTES, direct || drag ? PRESSED : IDLE);
        const int padEvents = 2;
        IndexRange.Apply(padEvents, i => _events[i].Signal());
    }
}

public sealed class Cfg(string name) : Service(name)
{
    private const int GET_CONFIG = 0x0001;
    private const int GET_CONFIG_SYSTEM = 0x0401;
    private const int GET_CONFIG_INTERNAL = 0x0801;
    private const int ENABLED = 1;
    private const int SIZE_INDEX = 2;
    private const int BUFFER_INDEX = 4;
    private const int CLEAR = 0;
    private const int EULA = 0x000D0000;
    private const int ACCEPTED = 0x7F;
    private const int LANGUAGE = 0x000A0002;
    private const int COUNTRY = 0x000B0000;
    private const int COUNTRY_OFFSET = 3;
    private const int USA = 49;
    private const int SOUND = 0x00070001;
    private const int USER_PROFILE = 0x000A0000;
    private const string USER_NAME = "Player", SECOND_NAME = "Player 2";
    private const int BIRTHDAY = 0x000A0001;
    private const int STEREO_CALIBRATION = 0x00050005;
    private const float EYE_DISTANCE = 62.0f;
    private const float VIEW_DISTANCE = 289.0f;
    private const int WIDTH_OFFSET = 8;
    private const float SCREEN_WIDTH = 76.8f;
    private const int HEIGHT_OFFSET = 12;
    private const float SCREEN_HEIGHT = 46.08f;
    private const int DEPTH_OFFSET = 16;
    private const float DEPTH_SCALE = 10.0f;
    private const int LIMIT_OFFSET = 20;
    private const float DEPTH_LIMIT = 5.0f;
    private const int ROTATION_OFFSET = 24;
    private const float ROTATION_ANGLE = 55.58f;
    private const int FOV_OFFSET = 28;
    private const float FIELD_OF_VIEW = 21.57f;
    private const string BLOCK_TRACE = "[cfg] block 0x{0:X8} (size {1}) left zero";
    private const int REGION = 0x0002;
    private const int GET_HASH = 0x0003;
    private const uint PLAYER_OFFSET = 1;
    private const int CONSOLE_LOW = 0x12345678;
    private const int CONSOLE_HIGH = 0x9ABC;
    private const int GET_REGION_FLAG = 0x0004;
    private const int GET_MODEL = 0x0005;
    private const int GET_2DS = 0x0006;
    private static readonly HashSet<uint> SEEN = new();

    private static void _TraceBlock(uint block, uint size)
    {
        lock (SEEN)
        {
            if (!SEEN.Add(block)) return;

            Runtime.Log(string.Format(BLOCK_TRACE, block, size));
        }
    }

    public override void Handle(IpcRequest r)
    {
        switch (r.Command)
        {
            case GET_CONFIG or GET_CONFIG_SYSTEM or GET_CONFIG_INTERNAL:
                {
                    var size = r[IpcRequest.PARAM_1];
                    var block = r[IpcRequest.PARAM_2];
                    var dst = r[IpcRequest.PARAM_4];
                    if (size != 0) M.Span(dst, checked((int)size)).Clear();
                    switch (block)
                    {
                        case EULA: M.W8(dst, ACCEPTED); M.W8(dst + 1, ACCEPTED); break;
                        case LANGUAGE: M.W8(dst, ENABLED); break;
                        case COUNTRY: M.W8(dst + SIZE_INDEX, ENABLED); M.W8(dst + COUNTRY_OFFSET, USA); break;
                        case SOUND: M.W8(dst, ENABLED); break;
                        case USER_PROFILE:
                            var profile = System.Runtime.InteropServices.MemoryMarshal.AsBytes((BotRaceService.SecondPlayer ? SECOND_NAME : USER_NAME).AsSpan());
                            var length = Math.Min(profile.Length, (int)size);
                            profile[..length].CopyTo(M.Span(dst, length));
                            break;
                        case BIRTHDAY: M.W8(dst, ENABLED); M.W8(dst + 1, ENABLED); break;
                        case STEREO_CALIBRATION:
                            M.W32(dst, BitConverter.SingleToUInt32Bits(EYE_DISTANCE));
                            M.W32(dst + BUFFER_INDEX, BitConverter.SingleToUInt32Bits(VIEW_DISTANCE));
                            M.W32(dst + WIDTH_OFFSET, BitConverter.SingleToUInt32Bits(SCREEN_WIDTH));
                            M.W32(dst + HEIGHT_OFFSET, BitConverter.SingleToUInt32Bits(SCREEN_HEIGHT));
                            M.W32(dst + DEPTH_OFFSET, BitConverter.SingleToUInt32Bits(DEPTH_SCALE));
                            M.W32(dst + LIMIT_OFFSET, BitConverter.SingleToUInt32Bits(DEPTH_LIMIT));
                            M.W32(dst + ROTATION_OFFSET, BitConverter.SingleToUInt32Bits(ROTATION_ANGLE));
                            M.W32(dst + FOV_OFFSET, BitConverter.SingleToUInt32Bits(FIELD_OF_VIEW));
                            break;
                        default:
                            _TraceBlock(block, size);
                            break;
                    }

                    r.Ok();
                    break;
                }
            case REGION: r.Ok(ENABLED); break;
            case GET_HASH: r.Ok(BotRaceService.SecondPlayer ? CONSOLE_LOW + PLAYER_OFFSET : CONSOLE_LOW, CONSOLE_HIGH); break;
            case GET_REGION_FLAG: r.Ok(ENABLED); break;
            case GET_MODEL: r.Ok(CLEAR); break;
            case GET_2DS: r.Ok(ENABLED); break;
            default: Unknown(r); break;
        }
    }
}

public sealed class Ptm(string name) : Service(name)
{
    private const int GET_ADAPTER = 0x0005;
    private const int CONNECTED = 1;
    private const int GET_SHELL = 0x0006;
    private const int GET_BATTERY = 0x0007;
    private const int FULL_BATTERY = 5;
    private const int GET_CHARGING = 0x0008;
    private const int INACTIVE = 0;
    private const int GET_PEDOMETER = 0x0009;
    private const int GET_STEPS = 0x000C;
    public override void Handle(IpcRequest r)
    {
        switch (r.Command)
        {
            case GET_ADAPTER: r.Ok(CONNECTED); break;
            case GET_SHELL: r.Ok(CONNECTED); break;
            case GET_BATTERY: r.Ok(FULL_BATTERY); break;
            case GET_CHARGING: r.Ok(INACTIVE); break;
            case GET_PEDOMETER: r.Ok(INACTIVE); break;
            case GET_STEPS: r.Ok(INACTIVE); break;
            default: Unknown(r); break;
        }
    }
}
