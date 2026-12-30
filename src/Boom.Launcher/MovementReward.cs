namespace Boom.Launcher;

internal sealed class MovementReward
{
    private const string SYNERGY_TITLE = "And this is where the Synergy started";
    private const string HEROES_TITLE = "The real heroes are the friends we make along the way.";
    private const string STORY_TASK = "Finish the story.", FULL_TASK = "Finish the game with 100% completion.";
    private const string HUB_LABEL = "Faster Hub Movement", STAGE_LABEL = "Faster Stage Movement";
    private const string HUB_HINT = "Increase the running speed of player-controlled heroes in hubs.";
    private const string STAGE_HINT = "Run faster in stages. Scripted chases keep their original speed.";
    private const string HUB_SETTING = "rol.faster-hub", STAGE_SETTING = "rol.faster-stage";
    internal static readonly MovementReward HUB = new(LyricAwards.Story, HUB_SETTING, HUB_LABEL, SYNERGY_TITLE, STORY_TASK, HUB_HINT);
    internal static readonly MovementReward STAGE = new(LyricAwards.Complete, STAGE_SETTING, STAGE_LABEL, HEROES_TITLE, FULL_TASK, STAGE_HINT);

    private readonly LyricAwards _required;
    internal readonly string Setting, Label, Title, Task, Hint;

    private MovementReward(LyricAwards required, string setting, string label, string title, string task, string hint)
    {
        _required = required;
        Setting = setting;
        Label = label;
        Title = title;
        Task = task;
        Hint = hint;
    }

    internal static MovementReward? For(Improvement item) => item switch
    {
        Improvement.HubRun => HUB,
        Improvement.StageRun => STAGE,
        _ => null
    };

    internal bool Locked(LyricAwards awards) => awards < _required;
}
