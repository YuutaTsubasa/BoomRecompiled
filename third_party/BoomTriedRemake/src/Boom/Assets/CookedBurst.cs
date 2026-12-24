using System.Buffers.Binary;

namespace Boom.Remake.Assets;

internal sealed record CookedBurst(uint Material, float Life, float Rate, int Columns, float InitialSize, float MiddleSize, float EndSize, float Gravity, float Alpha)
{
    public float Speed { get; init; }

    public static CookedBurst Read(Chunk emitter)
    {
        const int LIFE = 1, RATE = 9, MATERIAL = 13, UV_COLUMNS = 2, SIZE_START = 5, SIZE_MIDDLE = 9, SIZE_END = 13, ACCELERATION_Y = 5, ALPHA = 16;
        var parts = emitter.Children().Single(n => n.Tag == "EMPC").Children().ToDictionary(n => n.Tag);
        var core = parts["EMPH"].Payload.Span;
        var sizes = parts["EPTS"].Payload.Span;
        var size = F(sizes, SIZE_START);
        const int WORD = sizeof(float), MIN_COLUMNS = 1, INITIAL_SPEED = 5;
        var constant = sizes.Length < SIZE_END + WORD;
        return new(BinaryPrimitives.ReadUInt32LittleEndian(core[MATERIAL..]), F(core, LIFE), F(core, RATE),
            Math.Max(MIN_COLUMNS, checked((int)F(parts["EPUV"].Payload.Span, UV_COLUMNS))), size,
            constant ? size : F(sizes, SIZE_MIDDLE), constant ? size : F(sizes, SIZE_END),
            F(parts["EPNM"].Payload.Span, ACCELERATION_Y), (float)parts["EPCT"].Payload.Span[ALPHA] / byte.MaxValue)
            { Speed = parts.TryGetValue("EPIB", out var initial) && initial.Payload.Length >= INITIAL_SPEED + WORD ? F(initial.Payload.Span, INITIAL_SPEED) : default };
        static float F(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadSingleLittleEndian(data[offset..]);
    }
}
