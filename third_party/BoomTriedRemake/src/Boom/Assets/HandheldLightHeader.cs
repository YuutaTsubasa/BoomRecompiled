using System.Buffers.Binary;
using System.Numerics;

namespace Boom.Remake.Assets;

public readonly record struct HandheldLightHeader(uint Id, byte Type, Vector3 Color)
{
    private const byte AMBIENT = 0, DIRECTIONAL = 1;
    private const int TYPE_OFFSET = 1, RED = 7, GREEN = RED + 1, BLUE = GREEN + 1, POWER = 11, ID = 27;
    private const int REQUIRED_BYTES = ID + sizeof(uint);
    private const float ZERO_LENGTH = 0f;

    public static HandheldLightHeader Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < REQUIRED_BYTES)
            throw new InvalidDataException("Truncated handheld light header.");

        var color = new Vector3(bytes[RED], bytes[GREEN], bytes[BLUE]);
        var power = BinaryPrimitives.ReadSingleLittleEndian(bytes[POWER..]);
        if (!float.IsFinite(power))
            throw new InvalidDataException("Non-finite handheld light power.");

        var id = BinaryPrimitives.ReadUInt32LittleEndian(bytes[ID..]);
        return new(id, bytes[TYPE_OFFSET], color * (power / byte.MaxValue));
    }

    public (Vector3 Color, Vector3 Direction)? Sample(Vector3 forward) => Type switch
    {
        AMBIENT => (Color, Vector3.Zero),
        DIRECTIONAL when forward.LengthSquared() is > ZERO_LENGTH and < float.PositiveInfinity => (Color, Vector3.Normalize(forward)),
        _ => null
    };
}
