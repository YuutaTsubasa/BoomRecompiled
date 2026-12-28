using System.Buffers.Binary;
using static BitHelper;

namespace Boom.Wiiu;

internal static class VpadButtons
{
    internal const uint A = 0x8000, B = 0x4000, X = 0x2000, Y = 0x1000, LEFT = 0x0800, RIGHT = 0x0400, UP = 0x0200, DOWN = 0x0100;
    internal const uint ZL = 0x0080, ZR = 0x0040, L = 0x0020, R = 0x0010, PLUS = 0x0008, MINUS = 0x0004, STICK_R = 0x20000, STICK_L = 0x40000;
}

internal sealed class Kpad
{
    private struct Channel
    {
        internal bool Connected;
        internal uint Buttons, Previous;
        internal float LeftX, LeftY, RightX, RightY;
    }

    internal const int STATUS_SIZE = 0xF0;
    private const int PLAYERS = 3, NO_CONTROLLER = -2, NO_SAMPLES = -1, SUCCESS = 0;
    private const int EXTENSION = 0x5C, FORMAT = 0x5F;
    private const byte PRO_CONTROLLER = 0x1F, PRO_FORMAT = 0x16;
    private const int HELD = 0x60, TRIGGERED = 0x64, RELEASED = 0x68;
    private const int LEFT_X = 0x6C, LEFT_Y = 0x70, RIGHT_X = 0x74, RIGHT_Y = 0x78;

    private static readonly (uint Vpad, uint Pro)[] VPAD_TO_PRO =
    [
        (VpadButtons.A, 0x0010),
        (VpadButtons.B, 0x0040),
        (VpadButtons.X, 0x0008),
        (VpadButtons.Y, 0x0020),
        (VpadButtons.LEFT, 0x0002),
        (VpadButtons.RIGHT, 0x8000),
        (VpadButtons.UP, 0x0001),
        (VpadButtons.DOWN, 0x4000),
        (VpadButtons.ZL, 0x0080),
        (VpadButtons.ZR, 0x0004),
        (VpadButtons.L, 0x2000),
        (VpadButtons.R, 0x0200),
        (VpadButtons.PLUS, 0x0400),
        (VpadButtons.MINUS, 0x1000),
        (VpadButtons.STICK_L, 0x20000),
        (VpadButtons.STICK_R, 0x10000)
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

    private static uint _ProButtons(uint input, ReadOnlySpan<(uint Vpad, uint Pro)> mappings)
    {
        const uint none = 0;
        if (input == none || mappings is not [var (vpad, pro), .. var rest]) return none;

        return HasAny(input, vpad)
            ? Combine(pro, _ProButtons(Without(input, vpad), rest))
            : _ProButtons(input, rest);
    }

    internal int Read(uint channel, Span<byte> status, MouseInput? mouse = null)
    {
        if (channel >= PLAYERS) return NO_CONTROLLER;

        lock (_gate)
        {
            ref var pad = ref _pads[channel];
            if (!pad.Connected) return NO_CONTROLLER;

            if (status.Length < STATUS_SIZE) return NO_SAMPLES;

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

            uint buttons = _ProButtons(input, VPAD_TO_PRO);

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
