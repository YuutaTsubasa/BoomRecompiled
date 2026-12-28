using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class BackgroundTests
{
    private const ulong START = 0, SHORT = BackgroundPlayback.SWITCH_MS - 1;
    private const ulong AWAY = BackgroundPlayback.SWITCH_MS, LATER = AWAY + AWAY, RETURNED = LATER + AWAY;

    internal static void FocusChanges()
    {
        var pauses = new List<bool>();
        var playback = new BackgroundPlayback(pauses.Add);
        Equal(false, playback.Update(false, false, false, START));
        Equal(false, playback.Update(false, false, false, AWAY));
        Equal(false, playback.Muted);
        playback.Options = new(Mute: true, Pause: false);
        Equal(false, playback.Update(false, false, false, LATER));
        Equal(true, playback.Muted);
        Equal(false, playback.Update(false, true, false, RETURNED));
        Equal(false, playback.Muted);
        Equal(false, pauses.Any());

        playback.Options = new(Mute: true, Pause: true);
        Equal(false, playback.Update(false, false, false, START));
        Equal(false, playback.Update(false, false, false, SHORT));
        Equal(false, playback.Muted);
        Equal(true, playback.Update(false, false, false, AWAY));
        Equal(true, playback.Muted);
        Equal(true, playback.Update(false, false, false, LATER));
        Equal(false, playback.Update(true, false, false, RETURNED));
        Equal(false, playback.Muted);
        Equal(true, pauses.SequenceEqual([true, false]));

        pauses.Clear();
        playback.Options = new(Mute: false, Pause: true);
        Equal(false, playback.Update(false, false, false, START));
        Equal(true, playback.Update(false, false, false, AWAY));
        Equal(false, playback.Muted);
        Equal(true, playback.Update(true, false, true, LATER));
        Equal(true, playback.Update(false, true, true, LATER));
        Equal(true, pauses.Single());
        playback.Options = default;
        Equal(false, playback.Update(false, false, false, RETURNED));
        Equal(true, pauses.SequenceEqual([true, false]));
    }

    internal static void OptionsRoundTrip()
    {
        const string controls = "test.controls", invalid = "invalid";
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(temp.FullName, controls);
            var mute = Path.Combine(temp.FullName, BackgroundOptions.MUTE);
            var pause = Path.Combine(temp.FullName, BackgroundOptions.PAUSE);
            Equal(default(BackgroundOptions), BackgroundOptions.Load(null));
            Equal(default(BackgroundOptions), BackgroundOptions.Load(path));
            File.WriteAllText(mute, bool.TrueString);
            File.WriteAllText(pause, invalid);
            Equal(new BackgroundOptions(true, false), BackgroundOptions.Load(path));
            File.WriteAllText(pause, bool.TrueString);
            Equal(new BackgroundOptions(true, true), BackgroundOptions.Load(path));
            File.WriteAllText(mute, bool.FalseString);
            Equal(new BackgroundOptions(false, true), BackgroundOptions.Load(path));
        }
        finally { temp.Delete(true); }
    }
}
