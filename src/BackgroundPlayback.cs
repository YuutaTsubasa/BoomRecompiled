namespace Boom.Launcher;

internal readonly record struct BackgroundOptions(bool Mute, bool Pause)
{
    internal const string MUTE = "mute-in-background", PAUSE = "pause-in-background";

    internal static BackgroundOptions Load(string? controls)
    {
        var directory = Path.GetDirectoryName(controls);
        if (string.IsNullOrEmpty(directory)) return default;

        bool Enabled(string setting)
        {
            try
            {
                var path = Path.Combine(directory, setting);
                return File.Exists(path) && bool.TryParse(File.ReadAllText(path), out var on) && on;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        return new(Enabled(MUTE), Enabled(PAUSE));
    }
}

internal sealed class BackgroundPlayback(Action<bool> pauseGame)
{
    internal const ulong SWITCH_MS = 120;
    private ulong? _lostAt;
    private volatile bool _muted;
    private bool _paused;
    internal BackgroundOptions Options { get; set; }
    internal bool Muted => _muted;

    internal bool Update(bool primary, bool secondary, bool overlay, ulong now)
    {
        if (primary || secondary || overlay) _lostAt = null;
        else _lostAt ??= now;

        var background = _lostAt is { } lost && now - lost >= SWITCH_MS;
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
