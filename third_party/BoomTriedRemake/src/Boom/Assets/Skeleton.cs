using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using Boom.Remake.Collections;

namespace Boom.Remake.Assets;

internal sealed class Skeleton(Bone[] bones)
{
    private const int RECORD = 76, NAME = 44, PARENT = 4, RIGHT = 8, FORWARD = 20, POSITION = 32;
    private const int WORD = sizeof(float), ONE = 1;
    public Bone[] Bones { get; } = bones;

    public static Skeleton Read(Chunk skin)
    {
        var rows = skin.Children().ToDictionary(c => c.Tag);
        var count = BinaryPrimitives.ReadInt32LittleEndian(rows["SKHD"].Payload.Span[ONE..]);
        var bytes = rows["BONS"].Payload;
        if (bytes.Length != checked(count * RECORD))
            throw new InvalidDataException("Invalid ASAN bone array");
        var indexes = new Dictionary<uint, int>();
        var bones = new Bone[count];
        Sequence.Range(count, i =>
        {
            var row = bytes.Span.Slice(i * RECORD, RECORD);
            var hash = BinaryPrimitives.ReadUInt32LittleEndian(row);
            var parentId = BinaryPrimitives.ReadUInt32LittleEndian(row[PARENT..]);
            var parent = parentId == default ? -ONE : indexes[parentId];
            var right = Vector(row[RIGHT..]);
            var forward = Vector(row[FORWARD..]);
            var up = Vector3.Cross(forward, right);
            var pos = Vector(row[POSITION..]);
            var world = new Matrix4x4(right.X, right.Y, right.Z, default, up.X, up.Y, up.Z, default,
                forward.X, forward.Y, forward.Z, default, pos.X, pos.Y, pos.Z, ONE);
            if (!Matrix4x4.Invert(world, out var inverse))
                throw new InvalidDataException("Singular ASAN bind transform");
            var local = parent < default(int) ? world : world * bones[parent].InverseBind;
            var text = row[NAME..];
            var end = text.IndexOf((byte)default);
            bones[i] = new(hash, Encoding.ASCII.GetString(end < default(int) ? text : text[..end]), parent, local, inverse);
            indexes.Add(hash, i);
        });
        return new(bones);

        static Vector3 Vector(ReadOnlySpan<byte> s) => new(BinaryPrimitives.ReadSingleLittleEndian(s),
            BinaryPrimitives.ReadSingleLittleEndian(s[WORD..]), BinaryPrimitives.ReadSingleLittleEndian(s[(WORD + WORD)..]));
    }

    public void Pose(PoseClip clip, float frame, Matrix4x4[] world, Matrix4x4[] skin, bool inPlace = false)
    {
        Sequence.Range(Bones.Length, index =>
        {
            var bone = Bones[index];
            var local = bone.LocalBind;
            if (clip.Tracks.TryGetValue(bone.Id, out var tracks))
                local = tracks.Sample(local, frame, inPlace && bone.Parent < default(int));
            world[index] = bone.Parent < default(int) ? local : local * world[bone.Parent];
            skin[index] = bone.InverseBind * world[index];
        });
    }

    public Matrix4x4 Socket(PoseClip clip, float frame, int index)
    {
        var transform = Matrix4x4.Identity;
        Sequence.Repeat(() =>
        {
            if (index < default(int))
                return false;
            var bone = Bones[index];
            transform *= clip.Tracks.TryGetValue(bone.Id, out var tracks) ? tracks.Sample(bone.LocalBind, frame) : bone.LocalBind;
            index = bone.Parent;
            return true;
        });
        return transform;
    }
}
