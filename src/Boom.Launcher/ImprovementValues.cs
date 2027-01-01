using Boom.Wiiu;

namespace Boom.Launcher;

internal readonly record struct ImprovementValues(bool Accurate, bool KnucklesFix, RunSpeed FasterHub = RunSpeed.Off,
    RunSpeed FasterStage = RunSpeed.Off, bool Quick = false, bool Muted = false, bool Paused = false, bool Native60 = false,
    LyricLanguage Language = LyricLanguage.English, MusicOptions Music = default)
{
    internal ImprovementValues Apply(Improvement item, Library library) => item switch
    {
        Improvement.Language => this with { Language = _Save(Language.Next(), library.SaveLanguage) },
        Improvement.HubRun => this with { FasterHub = _Save(FasterHub.Next(), library.SaveFasterHub) },
        Improvement.StageRun => this with { FasterStage = _Save(FasterStage.Next(), library.SaveFasterStage) },
        Improvement.Native60 => this with { Native60 = _Save(!Native60, library.SaveNative60) },
        Improvement.KnucklesFix => this with { KnucklesFix = _Save(!KnucklesFix, library.SaveKnucklesFix) },
        Improvement.Completion => this with { Accurate = _Save(!Accurate, library.SaveAccurateCompletion) },
        Improvement.Link => this with { Quick = _Save(!Quick, library.SaveQuickLink) },
        Improvement.Mute => this with { Muted = _Save(!Muted, library.SaveMuteInBackground) },
        Improvement.Music => this with { Music = Music with { Mode = _Save(_Next(Music.Mode), library.SaveMusicMode) } },
        Improvement.Reduction => this with { Music = Music with { Reduction = _Save(_Next(Music.Reduction), library.SaveReduction) } },
        Improvement.Pause => this with { Paused = _Save(!Paused, library.SavePauseInBackground) },
        _ => this
    };

    private static T _Next<T>(T current) where T : struct, Enum
    {
        const int step = 1;
        var choices = Enum.GetValues<T>();
        return choices[(Array.IndexOf(choices, current) + step) % choices.Length];
    }

    private static T _Save<T>(T next, Action<T> save)
    {
        save(next);
        return next;
    }
}
