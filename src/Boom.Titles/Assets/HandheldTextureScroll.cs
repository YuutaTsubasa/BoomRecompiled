using System.Buffers.Binary;
using System.Numerics;

namespace Boom.Titles.Assets;

internal readonly record struct HandheldTextureScroll
{
    private readonly record struct Axis(float Speed, float Limit, float Steps)
    {
        public float At(double seconds)
        {
            if (Speed == STATIONARY_SPEED)
                return UV_ORIGIN;

            var position = seconds * Speed % Limit;
            if (position < UV_ORIGIN)
                position += Limit;

            return (float)(Steps > CONTINUOUS_STEPS ? Math.Truncate(position * Steps) / Steps : position);
        }
    }

    private const int VERSION_OFFSET = 0, CHANNEL_BYTES = 36, SPEED = 1, STEPS = 5, LIMIT = 9;
    private const int DELAY_MIN = 13, DELAY_MAX = 17, PLAY_TIME = 21, MODE = 33, CHANNEL = 34, FLAGS = 35;
    private const byte VERSION = 3, BASIC = 0, U = 0, V = 1;
    private const float STATIONARY_SPEED = 0f, UV_ORIGIN = 0f, CONTINUOUS_STEPS = 0f, NO_TIMER = 0f;
    private readonly Axis _u, _v;

    private HandheldTextureScroll(Axis u, Axis v) => (_u, _v) = (u, v);

    public bool ScrollsHorizontally => _u.Speed != STATIONARY_SPEED;
    public IEnumerable<double> CyclesPerSecond => new[] { _u, _v }.Where(axis => axis.Speed != STATIONARY_SPEED)
        .Select(axis => Math.Abs((double)axis.Speed) / axis.Limit);

    public Vector2 At(double seconds) => new(_u.At(seconds), _v.At(seconds));

    public static HandheldTextureScroll Read(IEnumerable<ReadOnlyMemory<byte>> channels) =>
        channels.Aggregate(default(HandheldTextureScroll), _Add);

    private static HandheldTextureScroll _Add(HandheldTextureScroll motion, ReadOnlyMemory<byte> payload)
    {
        var bytes = payload.Span;
        if (bytes.Length != CHANNEL_BYTES || bytes[VERSION_OFFSET] != VERSION || bytes[MODE] != BASIC || bytes[FLAGS] != BASIC
            || Number(DELAY_MIN) != NO_TIMER || Number(DELAY_MAX) != NO_TIMER || Number(PLAY_TIME) != NO_TIMER)
            return motion;

        var axis = new Axis(Number(SPEED), Number(LIMIT), Number(STEPS));
        if (axis.Speed == STATIONARY_SPEED || !float.IsFinite(axis.Speed) || !float.IsFinite(axis.Limit) || !float.IsFinite(axis.Steps) || axis.Limit <= UV_ORIGIN)
            return motion;

        return bytes[CHANNEL] switch
        {
            U => new(axis, motion._v),
            V => new(motion._u, axis),
            _ => motion
        };

        float Number(int offset) => BinaryPrimitives.ReadSingleLittleEndian(payload.Span[offset..]);
    }
}
