using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using Boom.Titles.Collections;

namespace Boom.Titles.Assets;

internal readonly record struct SceneObject(string Name, uint Definition, bool Placed, Matrix4x4 Transform,
    (float Degrees, float Period)? YRotation, SceneObject[] Children);

internal readonly record struct CookedScene(SceneObject[] Objects)
{
    private const byte TERMINATOR = 0;
    private const int FIRST_INDEX = 0;
    private const int PLACED_BIT = 0;
    private const float DIRECTION_W = 0;
    private const float STATIONARY = 0;
    private const int NOT_FOUND = -1;
    private const int CLASS = 1, COUNT = 9, OFFSETS = 13, VALUES = 15, TABLE = 29;
    private const int WORD = sizeof(uint), SHORT = sizeof(ushort);
    private const int POSITION_OFFSET = 26, NAME_OFFSET = 62, NAME_BYTES = 32;
    private const int COMPONENT_BYTES = sizeof(float), RIGHT_OFFSET = 2, FORWARD_OFFSET = 14, SCALE_OFFSET = 38;
    private const int FLAGS_OFFSET = 50, DEFINITION_OFFSET = 58;
    private const string ARCHIVE = "ASWW", FORM = "FORM", PROFILE = "PROF", INSTANCE = "GINS", HEADER = "GINH", TAG = "TAG2";
    private static readonly uint Y_PERIOD = Xmb.Hash("YAnglePeriod"), Y_DEGREES = Xmb.Hash("YAngleAmplitude");

    public static CookedScene Read(byte[] archive)
    {
        var root = Chunk.Children(archive).Single(c => c.Tag is ARCHIVE or FORM);
        var world = root.Tag == FORM ? root : root.Children().Single(c => c.Tag == FORM);
        var profiles = world.Children().Where(c => c.Tag == PROFILE).SelectMany(p => p.Children());
        return new(profiles.Where(c => c.Tag == INSTANCE).Select(_Instance).ToArray());
    }

    private static SceneObject _Instance(Chunk container)
    {
        var children = container.Children().ToArray();
        var span = children.Single(h => h.Tag == HEADER).Payload.Span;
        var name = span.Slice(NAME_OFFSET, NAME_BYTES);
        var end = name.IndexOf((byte)TERMINATOR);
        var rotation = children.Where(c => c.Tag == TAG).Select(c => _Rotation(c, Y_PERIOD, Y_DEGREES)).FirstOrDefault(t => t.HasValue);
        return new(Encoding.ASCII.GetString(end < FIRST_INDEX ? name : name[..end]),
            BinaryPrimitives.ReadUInt32LittleEndian(span[DEFINITION_OFFSET..]),
            BitHelper.HasAny(BinaryPrimitives.ReadUInt32LittleEndian(span[FLAGS_OFFSET..]), BitHelper.Flag(PLACED_BIT)),
            _Transform(span), rotation, children.Where(c => c.Tag == INSTANCE).Select(_Instance).ToArray());
    }

    private static Matrix4x4 _Transform(ReadOnlySpan<byte> span)
    {
        const float homogeneous = 1f;
        var right = Point(span[RIGHT_OFFSET..]);
        var forward = Point(span[FORWARD_OFFSET..]);
        var scale = Point(span[SCALE_OFFSET..]);
        var position = Point(span[POSITION_OFFSET..]);
        var up = Vector3.Cross(forward, right) * scale.Y;
        right *= scale.X;
        forward *= scale.Z;
        return new(right.X, right.Y, right.Z, DIRECTION_W, up.X, up.Y, up.Z, DIRECTION_W,
            forward.X, forward.Y, forward.Z, DIRECTION_W, position.X, position.Y, position.Z, homogeneous);

        static Vector3 Point(ReadOnlySpan<byte> pos) => new(BinaryPrimitives.ReadSingleLittleEndian(pos),
            BinaryPrimitives.ReadSingleLittleEndian(pos[COMPONENT_BYTES..]), BinaryPrimitives.ReadSingleLittleEndian(pos[(COMPONENT_BYTES + COMPONENT_BYTES)..]));
    }

    private static (float Degrees, float Period)? _Rotation(Chunk chunk, uint periodKey, uint degreesKey)
    {
        const uint ROTATION = 0xd044899a;
        var period = _Attribute(chunk, ROTATION, periodKey);
        if (period == null)
            return null;

        var seconds = BitConverter.UInt32BitsToSingle(period.Value);
        var degrees = BitConverter.UInt32BitsToSingle(_Attribute(chunk, ROTATION, degreesKey).GetValueOrDefault());
        return seconds > STATIONARY && degrees != STATIONARY ? (degrees, seconds) : null;
    }

    private static uint? _Attribute(Chunk chunk, uint kind, uint key) => _Field(chunk, kind, key) is {} field
        ? BinaryPrimitives.ReadUInt32LittleEndian(field.Span) : null;

    private static ReadOnlyMemory<byte>? _Field(Chunk chunk, uint kind, uint key)
    {
        var data = chunk.Payload;
        uint Word(int p) => BinaryPrimitives.ReadUInt32LittleEndian(data.Span[p..]);
        int Short(int p) => BinaryPrimitives.ReadUInt16LittleEndian(data.Span[p..]);
        if (Word(CLASS) != kind)
            return null;

        var count = checked((int)Word(COUNT));
        var index = Enumerable.Range(FIRST_INDEX, count).FirstOrDefault(i => Word(TABLE + i * WORD) == key, NOT_FOUND);
        return index < FIRST_INDEX ? (ReadOnlyMemory<byte>?)null : data[(TABLE + Short(VALUES) + Short(TABLE + Short(OFFSETS) + index * SHORT))..];
    }

}

internal sealed class Chunk(string tag, ReadOnlyMemory<byte> payload)
{
    private const int START = 0;
    public string Tag { get; } = tag;
    public ReadOnlyMemory<byte> Payload { get; } = payload;

    private const int SIZE_BYTES = sizeof(int);
    private const int TAG_BYTES = 4;
    private const int HEADER_BYTES = TAG_BYTES + SIZE_BYTES;

    public IEnumerable<Chunk> Children() => Children(Payload);

    public static IEnumerable<Chunk> Children(ReadOnlyMemory<byte> data)
    {
        var offset = START;
        return Sequence.Unfold<Chunk>(data.Length, Next);

        (bool, Chunk) Next()
        {
            if (offset == data.Length)
                return (false, null!);

            var remaining = data.Span[offset..];
            if (remaining.Length < HEADER_BYTES)
                throw new InvalidDataException("Incomplete ASAN chunk header");

            var size = BinaryPrimitives.ReadInt32LittleEndian(remaining[TAG_BYTES..]);
            if (size < SIZE_BYTES || size > remaining.Length - TAG_BYTES)
                throw new InvalidDataException($"Invalid ASAN chunk at {offset}");

            var tag = Encoding.ASCII.GetString(remaining[..TAG_BYTES]);
            var payload = data.Slice(offset + HEADER_BYTES, size - SIZE_BYTES);
            offset += TAG_BYTES + size;
            return (true, new(tag, payload));
        }
    }
}
