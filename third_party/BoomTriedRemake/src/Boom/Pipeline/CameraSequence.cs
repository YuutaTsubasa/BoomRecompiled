using System.Numerics;

namespace Boom.Remake.Assets;

internal sealed record CameraShot(string Name, float Frames, JointTracks Transform, KeyTrack? FieldOfView);

internal sealed class CameraSequence
{
    private const float DEFAULT_FOV = 45f;
    private const int PREVIOUS = 1;
    private static readonly uint CAMERA = Xmb.Hash("Camera");
    private readonly float _frames;
    public CameraShot[] Shots { get; }
    public float FramesPerSecond { get; }

    public CameraSequence(float framesPerSecond, CameraShot[] shots)
    {
        if (!float.IsFinite(framesPerSecond) || framesPerSecond <= default(float) || shots.Length == default
            || shots.Any(s => !float.IsFinite(s.Frames) || s.Frames <= default(float)))
            throw new InvalidDataException("Invalid camera sequence duration.");
        FramesPerSecond = framesPerSecond;
        Shots = shots;
        _frames = shots.Sum(s => s.Frames);
    }

    public static CameraSequence FromDirector(DiscAsset director, CookedModels models, string sequence)
    {
        var cycle = Xmb.Read(director).SelectMany(n => n.Descendants()).Single(n =>
            n.Text("Name") == sequence && n.Children.Any(c => c.Text("Anim") != null));
        var names = cycle.Children.Select(c => c.Text("Anim")).OfType<string>().ToArray();
        var shots = names.Where((name, i) => i == default || name != names[i - PREVIOUS]).Select(name =>
        {
            var clip = models.Animations.Single(a => a.Key.EndsWith("/" + name + ".anim", StringComparison.OrdinalIgnoreCase)).Value.Take(name);
            return new CameraShot(name, clip.Frames, clip.Tracks[CAMERA], clip.CameraFov);
        }).ToArray();
        return new(PoseClip.FRAME_RATE, shots);
    }

    public (Matrix4x4 Pose, float FieldOfView) At(double seconds)
    {
        var frame = seconds * FramesPerSecond % _frames;
        var shot = Shots.First(s =>
        {
            if (frame < s.Frames)
                return true;
            frame -= s.Frames;
            return false;
        });
        return (shot.Transform.Sample(Matrix4x4.Identity, (float)frame), shot.FieldOfView?.Sample((float)frame, false).X ?? DEFAULT_FOV);
    }
}
