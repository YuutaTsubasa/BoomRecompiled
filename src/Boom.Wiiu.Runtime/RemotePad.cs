using System.Buffers.Binary;
using static BitHelper;

namespace Boom.Wiiu;

internal readonly record struct RemotePad(uint Buttons, float Lx, float Ly, float Rx, float Ry)
{
    internal const int BYTES = 8;
    private const int LX = 4, LY = 5, RX = 6, RY = 7;

    private static float _Axis(byte value)
    {
        const int minimum = -127;
        return Math.Max(minimum, (int)unchecked((sbyte)value)) / (float)sbyte.MaxValue;
    }

    internal void Encode(Span<byte> data)
    {
        static byte Axis(float value) => unchecked((byte)(sbyte)MathF.Round(value * sbyte.MaxValue));
        BinaryPrimitives.WriteUInt32LittleEndian(data, Buttons);
        data[LX] = Axis(Lx);
        data[LY] = Axis(Ly);
        data[RX] = Axis(Rx);
        data[RY] = Axis(Ry);
    }

    internal static RemotePad Decode(ReadOnlySpan<byte> data)
    {
        const uint buttons = 0x6fffc;
        return new(Mask(BinaryPrimitives.ReadUInt32LittleEndian(data), buttons),
            _Axis(data[LX]), _Axis(data[LY]), _Axis(data[RX]), _Axis(data[RY]));
    }
}
