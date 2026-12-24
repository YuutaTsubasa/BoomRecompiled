using System.Numerics;

namespace Boom.Titles.Assets;

internal readonly record struct CameraShot(string Name, float Frames, JointTracks Transform, KeyTrack? FieldOfView);

internal sealed class CameraSequence
{
    private const float MIN_FPS = 0;
    private const int FIRST_SHOT = 0;
    private const string NAME = "Name";
    private const string ANIMATION = "Anim";
    private const string SEPARATOR = "/";
    private const string EXTENSION = ".anim";
    private const float DEFAULT_FOV = 45f;
    private const int PREVIOUS = 1;
    private static readonly uint CAMERA = Xmb.Hash("Camera");
    private readonly float _frames;
    public CameraShot[] Shots { get; }
    public float FramesPerSecond { get; }

    public CameraSequence(float framesPerSecond, CameraShot[] shots)
    {
        if (!float.IsFinite(framesPerSecond) || framesPerSecond <= MIN_FPS || shots.Length == FIRST_SHOT
            || shots.Any(s => !float.IsFinite(s.Frames) || s.Frames <= MIN_FPS))
            throw new InvalidDataException("Invalid camera sequence duration.");

        FramesPerSecond = framesPerSecond;
        Shots = shots;
        _frames = shots.Sum(s => s.Frames);
    }

    public static CameraSequence FromDirector(DiscAsset director, CookedModels models, string sequence)
    {
        var cycle = Xmb.Read(director).SelectMany(n => n.Descendants()).Single(n =>
            n.Text(NAME) == sequence && n.Children.Any(c => c.Text(ANIMATION) != null));
        var names = cycle.Children.Select(c => c.Text(ANIMATION)).OfType<string>().ToArray();
        var shots = names.Where((name, i) => i == FIRST_SHOT || name != names[i - PREVIOUS]).Select(name =>
        {
            var clip = models.Animations.Single(a => a.Key.EndsWith(SEPARATOR + name + EXTENSION, StringComparison.OrdinalIgnoreCase)).Value.Take(name);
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
