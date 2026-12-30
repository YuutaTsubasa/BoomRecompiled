namespace Boom.Launcher;

internal readonly record struct ImprovementValues(bool Accurate, bool KnucklesFix, RunSpeed FasterHub = RunSpeed.Off,
    RunSpeed FasterStage = RunSpeed.Off, bool Quick = false, bool Muted = false, bool Paused = false)
{
    internal ImprovementValues Apply(Improvement item, Library library, int delta) => item switch
    {
        Improvement.HubRun => this with { FasterHub = _Save(FasterHub.Next(delta), library.SaveFasterHub) },
        Improvement.StageRun => this with { FasterStage = _Save(FasterStage.Next(delta), library.SaveFasterStage) },
        Improvement.KnucklesFix => this with { KnucklesFix = _Save(!KnucklesFix, library.SaveKnucklesFix) },
        Improvement.Completion => this with { Accurate = _Save(!Accurate, library.SaveAccurateCompletion) },
        Improvement.Link => this with { Quick = _Save(!Quick, library.SaveQuickLink) },
        Improvement.Mute => this with { Muted = _Save(!Muted, library.SaveMuteInBackground) },
        Improvement.Pause => this with { Paused = _Save(!Paused, library.SavePauseInBackground) },
        _ => this
    };

    private static T _Save<T>(T next, Action<T> save)
    {
        save(next);
        return next;
    }
}
