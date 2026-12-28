using System.Buffers.Binary;
using static BitHelper;

namespace Boom.Wiiu;

// P1 uses VPAD. P2–P4 are Wii U Pro Controllers on KPAD channels 0–2.
internal sealed class Kpad
{
    internal const int STATUS_SIZE = 0xF0;
    private const int PLAYERS = 3, NO_CONTROLLER = -2, NO_SAMPLES = -1, SUCCESS = 0;
    private const int EXTENSION = 0x5C, FORMAT = 0x5F;
    private const byte PRO_CONTROLLER = 0x1F, PRO_FORMAT = 0x16;
    private const int HELD = 0x60, TRIGGERED = 0x64, RELEASED = 0x68;
    private const int LEFT_X = 0x6C, LEFT_Y = 0x70, RIGHT_X = 0x74, RIGHT_Y = 0x78;

    private struct Channel
    {
        internal bool Connected;
        internal uint Buttons, Previous;
        internal float LeftX, LeftY, RightX, RightY;
    }

    // The host bindings produce VPAD masks. KPAD uses a different bit order.
    private static readonly (uint Vpad, uint Pro)[] BUTTONS =
    [
        (0x8000, 0x0010), (0x4000, 0x0040), (0x2000, 0x0008), (0x1000, 0x0020), // A B X Y
        (0x0800, 0x0002), (0x0400, 0x8000), (0x0200, 0x0001), (0x0100, 0x4000), // Left Right Up Down
        (0x0080, 0x0080), (0x0040, 0x0004), (0x0020, 0x2000), (0x0010, 0x0200), // ZL ZR L R
        (0x0008, 0x0400), (0x0004, 0x1000), (0x40000, 0x20000), (0x20000, 0x10000) // + - L3 R3
    ];

    private readonly Channel[] _pads = new Channel[PLAYERS];
    private readonly Lock _gate = new();

    internal void Set(int channel, bool connected, uint buttons, float lx, float ly, float rx, float ry)
    {
        if ((uint)channel >= PLAYERS) return;

        lock (_gate)
        {
            ref var pad = ref _pads[channel];
            if (!connected)
            {
                pad = default;
                return;
            }

            pad.Connected = true;
            pad.Buttons = buttons;
            pad.LeftX = lx;
            pad.LeftY = ly;
            pad.RightX = rx;
            pad.RightY = ry;
        }
    }

    internal int Read(uint channel, Span<byte> status, MouseInput? mouse = null)
    {
        if (channel >= PLAYERS) return NO_CONTROLLER;

        lock (_gate)
        {
            ref var pad = ref _pads[channel];
            if (!pad.Connected) return NO_CONTROLLER;

            if (status.Length < STATUS_SIZE) return NO_SAMPLES;

            // Return one sample. Only the Pro extension carries buttons and sticks.
            status[..STATUS_SIZE].Clear();
            status[EXTENSION] = PRO_CONTROLLER;
            status[FORMAT] = PRO_FORMAT;
            var (rx, ry) = (pad.RightX, pad.RightY);
            var input = pad.Buttons;
            if (mouse?.Active == true)
            {
                var sampled = mouse.Sample((int)channel + 1, System.Diagnostics.Stopwatch.GetTimestamp(), ref rx, ref ry);
                input = Combine(input, sampled);
            }

            const uint none = 0;
            uint buttons = none;
            foreach (var (vpad, pro) in BUTTONS)
                if (HasAny(input, vpad)) buttons = Combine(buttons, pro);

            BinaryPrimitives.WriteUInt32BigEndian(status[HELD..], buttons);
            BinaryPrimitives.WriteUInt32BigEndian(status[TRIGGERED..], Without(buttons, pad.Previous));
            BinaryPrimitives.WriteUInt32BigEndian(status[RELEASED..], Without(pad.Previous, buttons));
            BinaryPrimitives.WriteSingleBigEndian(status[LEFT_X..], pad.LeftX);
            BinaryPrimitives.WriteSingleBigEndian(status[LEFT_Y..], pad.LeftY);
            BinaryPrimitives.WriteSingleBigEndian(status[RIGHT_X..], rx);
            BinaryPrimitives.WriteSingleBigEndian(status[RIGHT_Y..], ry);
            pad.Previous = buttons;
            return SUCCESS;
        }
    }
}
