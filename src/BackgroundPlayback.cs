namespace Boom.Launcher;

internal enum MusicMode { Off, Dialogue, Background, Both, Always }
internal enum MusicReduction { Half, ThreeQuarters, Full, Quarter }

internal readonly record struct MusicOptions(MusicMode Mode, MusicReduction Reduction)
{
    internal const string MODE = "music-mode", REDUCTION = "music-reduction";
    internal const float UNITY = 1f;

    internal static MusicOptions Parse(string? mode, string? reduction) =>
        new(_Read<MusicMode>(mode), _Read<MusicReduction>(reduction));

    private static T _Read<T>(string? text) where T : struct, Enum =>
        Enum.TryParse<T>(text, out var value) && Enum.IsDefined(value) && value.ToString() == text ? value : default;

    internal float Gain(bool dialogue, bool background)
    {
        const float quarter = 0.25f, half = 0.5f, threeQuarters = 0.75f, silent = 0f;
        var lower = Mode switch
        {
            MusicMode.Always => true,
            MusicMode.Background => background,
            MusicMode.Dialogue => dialogue,
            MusicMode.Both => dialogue || background,
            _ => false
        };
        if (!lower) return UNITY;

        return Reduction switch
        {
            MusicReduction.Quarter => threeQuarters,
            MusicReduction.ThreeQuarters => quarter,
            MusicReduction.Full => silent,
            _ => half
        };
    }
}

internal struct MusicLevel
{
    private float _original, _applied;
    internal bool Reduced { get; private set; }

    internal float Apply(float current, float gain)
    {
        if (!Reduced || current != _applied) _original = current;
        Reduced = gain != MusicOptions.UNITY;
        _applied = _original * gain;
        return _applied;
    }
}

internal readonly record struct BackgroundOptions(bool Mute, bool Pause, MusicOptions Music = default)
{
    internal const string MUTE = "mute-in-background", PAUSE = "pause-in-background";

    internal static BackgroundOptions Load(string? controls)
    {
        var directory = Path.GetDirectoryName(controls);
        if (string.IsNullOrEmpty(directory)) return default;

        string? Read(string setting)
        {
            try
            {
                var path = Path.Combine(directory, setting);
                return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        bool Enabled(string setting) => bool.TryParse(Read(setting), out var on) && on;
        return new(Enabled(MUTE), Enabled(PAUSE), MusicOptions.Parse(Read(MusicOptions.MODE), Read(MusicOptions.REDUCTION)));
    }
}

internal sealed class BackgroundPlayback(Action<bool> pauseGame)
{
    internal const ulong SWITCH_MS = 120;
    private ulong? _lostAt;
    private volatile bool _muted, _background;
    internal float MusicGain(bool dialogue) => Options.Music.Gain(dialogue, _background);
    private bool _paused;
    internal BackgroundOptions Options { get; set; }
    internal bool Muted => _muted;

    internal bool Update(bool primary, bool secondary, bool overlay, ulong now)
    {
        if (primary || secondary || overlay) _lostAt = null;
        else _lostAt ??= now;

        var background = _lostAt is { } lost && now - lost >= SWITCH_MS;
        _background = background;
        _muted = background && Options.Mute;
        var pause = overlay || background && Options.Pause;
        if (pause != _paused)
        {
            pauseGame(pause);
            _paused = pause;
        }

        return pause;
    }
}
