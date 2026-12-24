using System.Buffers.Binary;
using System.Numerics;

namespace Boom.Titles.Assets;

internal sealed class AnimationFile(Chunk[] sources)
{
    private const string FORM = "FORM";
    private const string ANIMATION = "ANIM";
    private readonly Lazy<(Lazy<PoseClip>[] All, Dictionary<uint, Lazy<PoseClip>> ById)> _index = new(() =>
    {
        var takes = sources.SelectMany(s => s.Children().Single(c => c.Tag == FORM).Children().Where(c => c.Tag == ANIMATION))
            .Select(c => (Id: PoseClip.Identifier(c.Payload), Clip: new Lazy<PoseClip>(() => PoseClip.Read(c.Payload)))).ToArray();
        return (takes.Select(t => t.Clip).ToArray(), takes.DistinctBy(t => t.Id).ToDictionary(t => t.Id, t => t.Clip));
    });
    public Lazy<PoseClip>[] Takes => _index.Value.All;
    public IReadOnlyDictionary<uint, Lazy<PoseClip>> NamedTakes => _index.Value.ById;
    public PoseClip Take(string name) => _index.Value.ById[Xmb.Hash(name)].Value;
}

internal sealed partial class PoseClip
{
    private const float MIN_DURATION = 0;
    private const int FIRST_INDEX = 0;
    private const float MIN_SQUARED = 0;
    private const int UNIT = 1, HEADER = 5, SIGNATURE = 8, METADATA = 12, CHANNEL = 20, WORD = sizeof(int), SHORT = sizeof(ushort);
    private const int BONE = 8, PROPERTY = 12, KEYS = 16, POSITION = 7, ROTATION_LONG = 3, ROTATION_SMALL = 10;
    private const int KEY_SMALL = 6, KEY_LONG = 8, X = 0, Y = 1, Z = 2, W = 3, BITS = 10, OMIT = 30, OMIT_MASK = 0x03, COMPONENT_MASK = 0x3FF;
    private const int SCALAR = 0, VECTOR = 1, SCALE_BYTE = 8, FLOAT_KEY = 16, SCALE_KEY = 4, SCALE_UNIT = 64;
    private const int POS_BIAS = 32768, ROT_BIAS = 32767, POS_SCALE = 4096, ROTATION_CENTER = 511;
    public const float FRAME_RATE = 30f;
    public KeyTrack? CameraFov { get; init; }
    private static readonly uint CAMERA = Xmb.Hash("Camera"), FOV = Xmb.Hash("Fov");
    private static readonly float QUANTUM = UNIT / (MathF.Sqrt(Z) * ROTATION_CENTER);
    private static readonly uint POS = Xmb.Hash("Pos"), ROT = Xmb.Hash("Rot"), SCALE = Xmb.Hash("Scale");
    public static uint Identifier(ReadOnlyMemory<byte> data)
    {
        var count = BinaryPrimitives.ReadInt32LittleEndian(data.Span[UNIT..]);
        return BinaryPrimitives.ReadUInt32LittleEndian(data.Span[checked(HEADER + count * SIGNATURE)..]);
    }

    public static PoseClip Read(ReadOnlyMemory<byte> data)
    {
        var count = Int(UNIT);
        var info = checked(HEADER + count * SIGNATURE);
        var seconds = BinaryPrimitives.ReadSingleLittleEndian(data.Span[(info + WORD)..]);
        if (Int(info + SIGNATURE) != count || !float.IsFinite(seconds) || seconds < MIN_DURATION)
            throw new InvalidDataException("Invalid ASAN animation channels");

        var channels = info + METADATA;
        var cursor = checked(channels + count * CHANNEL);
        var tracks = new Dictionary<uint, JointTracks>();
        KeyTrack? cameraFov = null;
        Collections.Sequence.Range(count, i =>
        {
            var channel = channels + i * CHANNEL;
            var kind = Int(channel);
            var bone = unchecked((uint)Int(channel + BONE));
            var property = unchecked((uint)Int(channel + PROPERTY));
            var keys = Int(channel + KEYS);
            _ValidateTrack(data, i, keys, kind, property);
            if (_SkipScalar(kind, bone, property))
            {
                cursor = checked(cursor + keys * KEY_LONG);
                if (cursor > data.Length)
                    throw new InvalidDataException("Truncated ASAN scalar channel");

                return;
            }

            var keyTrack = _ReadKeys(data, kind, keys, ref cursor);
            var previous = tracks.GetValueOrDefault(bone);
            if (kind == SCALAR)
                cameraFov = keyTrack;
            else
                tracks[bone] = kind switch { VECTOR or POSITION => previous with { Translation = keyTrack }, SCALE_BYTE => previous with { Scale = keyTrack }, _ => previous with { Rotation = keyTrack } };
        });
        if (data.Length - cursor >= WORD)
            throw new InvalidDataException("Trailing ASAN animation keys");

        return new(unchecked((uint)Int(info)), Math.Max(UNIT, MathF.Round(seconds * FRAME_RATE)), tracks) { CameraFov = cameraFov };

        int Int(int offset) => BinaryPrimitives.ReadInt32LittleEndian(data.Span[offset..]);
    }

    private static bool _SkipScalar(int kind, uint bone, uint property) =>
        kind == SCALAR && (bone != CAMERA || property != FOV);

    private static void _ValidateTrack(ReadOnlyMemory<byte> data, int i, int keys, int kind, uint property)
    {
        const int MIN_KEYS = 1;
        if (keys < MIN_KEYS || Int(HEADER + i * SIGNATURE) != kind || Int(HEADER + i * SIGNATURE + WORD) != keys
            || !(kind is VECTOR or POSITION && property == POS || kind is ROTATION_SMALL or ROTATION_LONG && property == ROT
                || kind == SCALE_BYTE && property == SCALE || kind == SCALAR))
            throw new InvalidDataException($"Unsupported ASAN joint track {kind}");

        int Int(int offset) => BinaryPrimitives.ReadInt32LittleEndian(data.Span[offset..]);
    }

    private static KeyTrack _ReadKeys(ReadOnlyMemory<byte> data, int kind, int keys, ref int cursor)
    {
        var offset = cursor;
        var stride = kind switch { VECTOR => FLOAT_KEY, SCALE_BYTE => SCALE_KEY, ROTATION_SMALL => KEY_SMALL, _ => KEY_LONG };
        var frames = new float[keys];
        var values = new Vector4[keys];
        Collections.Sequence.Range(keys, k =>
        {
            var p = data.Span.Slice(offset, stride);
            frames[k] = kind switch { VECTOR or SCALAR => BinaryPrimitives.ReadSingleLittleEndian(p) * FRAME_RATE, SCALE_BYTE => p[X], _ => BinaryPrimitives.ReadUInt16LittleEndian(p) };
            if (k > FIRST_INDEX && frames[k] < frames[k - UNIT])
                throw new InvalidDataException("Unsorted ASAN animation keys");

            values[k] = kind switch
            {
                VECTOR => new(BinaryPrimitives.ReadSingleLittleEndian(p[WORD..]), BinaryPrimitives.ReadSingleLittleEndian(p[(WORD + WORD)..]), BinaryPrimitives.ReadSingleLittleEndian(p[(stride - WORD)..]), MIN_SQUARED),
                SCALAR => new(BinaryPrimitives.ReadSingleLittleEndian(p[WORD..]), MIN_SQUARED, MIN_SQUARED, MIN_SQUARED),
                SCALE_BYTE => new(p[Y] / (float)SCALE_UNIT, p[Z] / (float)SCALE_UNIT, p[W] / (float)SCALE_UNIT, MIN_SQUARED),
                _ => _Decode(kind, p[SHORT..])
            };
            offset += stride;
        });
        cursor = offset;
        return new(frames, values);
    }

    private static Vector4 _Decode(int kind, ReadOnlySpan<byte> value)
    {
        if (kind == ROTATION_SMALL)
        {
            var word = BinaryPrimitives.ReadUInt32LittleEndian(value);
            var omit = (int)BitHelper.Extract(word, OMIT, OMIT_MASK);
            var packed = (Span<float>)stackalloc float[W + UNIT];
            var source = FIRST_INDEX;
            var sum = MIN_DURATION;
            Fill(X, ref source, ref sum, packed, word, omit);
            Fill(Y, ref source, ref sum, packed, word, omit);
            Fill(Z, ref source, ref sum, packed, word, omit);
            Fill(W, ref source, ref sum, packed, word, omit);
            packed[omit] = MathF.Sqrt(Math.Max(MIN_SQUARED, UNIT - sum));
            return Vector4.Normalize(new(packed[X], packed[Y], packed[Z], packed[W]));
        }

        var x = BinaryPrimitives.ReadUInt16LittleEndian(value);
        var y = BinaryPrimitives.ReadUInt16LittleEndian(value[SHORT..]);
        var z = BinaryPrimitives.ReadUInt16LittleEndian(value[(SHORT + SHORT)..]);
        if (kind == POSITION)
            return new((x - POS_BIAS) / (float)POS_SCALE, (y - POS_BIAS) / (float)POS_SCALE, (z - POS_BIAS) / (float)POS_SCALE, MIN_SQUARED);

        var xyz = new Vector3(x - ROT_BIAS, y - ROT_BIAS, z - ROT_BIAS) / ROT_BIAS;
        return Vector4.Normalize(new(xyz, MathF.Sqrt(Math.Max(MIN_SQUARED, UNIT - xyz.LengthSquared()))));

        static void Fill(int axis, ref int source, ref float sum, Span<float> result, uint word, int omitted)
        {
            if (axis == omitted)
                return;

            var v = ((int)BitHelper.Extract(word, source++ * BITS, COMPONENT_MASK) - ROTATION_CENTER) * QUANTUM;
            result[axis] = v;
            sum += v * v;
        }
    }
}
