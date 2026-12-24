using System.Numerics;

namespace Boom.Titles.Assets;

internal sealed partial class PoseClip(uint id, float frames, Dictionary<uint, JointTracks> tracks)
{
    public uint Id { get; } = id;
    public float Frames { get; } = frames;
    public Dictionary<uint, JointTracks> Tracks { get; } = tracks;
}

internal readonly record struct KeyTrack(float[] Frames, Vector4[] Values)
{
    private const int KEY_STEP = 1, FIRST_KEY = 0;
    public Vector4 Sample(float frame, bool rotation)
    {
        if (Frames.Length == KEY_STEP || frame <= Frames.First())
            return Values.First();

        if (frame >= Frames.Last())
            return Values.Last();

        var index = Array.BinarySearch(Frames, frame);
        var left = index >= FIRST_KEY ? index : -index - KEY_STEP - KEY_STEP;
        var right = left + KEY_STEP;
        var t = (frame - Frames[left]) / (Frames[right] - Frames[left]);
        if (!rotation)
            return Vector4.Lerp(Values[left], Values[right], t);

        var a = Values[left];
        var b = Values[right];
        var q = Quaternion.Slerp(new(a.X, a.Y, a.Z, a.W), new(b.X, b.Y, b.Z, b.W), t);
        return new(q.X, q.Y, q.Z, q.W);
    }
}

internal readonly record struct JointTracks(KeyTrack? Translation, KeyTrack? Rotation, KeyTrack? Scale = null)
{
    private const float FIRST_FRAME = 0;

    public Matrix4x4 Sample(Matrix4x4 bind, float frame, bool inPlace = false)
    {
        var local = Rotation?.Sample(frame, true) is Vector4 q
            ? Matrix4x4.CreateFromQuaternion(new(q.X, q.Y, q.Z, q.W)) : bind;
        if (Scale?.Sample(frame, false) is Vector4 s)
            local = Matrix4x4.CreateScale(s.X, s.Y, s.Z) * local;
        local.Translation = Translation?.Sample(inPlace ? FIRST_FRAME : frame, false) is Vector4 t
            ? new(t.X, t.Y, t.Z) : bind.Translation;
        return local;
    }
}
