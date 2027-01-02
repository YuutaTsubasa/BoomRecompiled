using Boom.Formats.Wiiu;

namespace Boom.Launcher;

internal enum RoomAction { Local, Create, Join }

internal enum ExtraSection { Progress, Guide, Backups, Improvement, Achievements, Online }

internal enum Improvement { Mute, Pause, Music, Reduction, Completion, HubRun, StageRun, Language, AddOn, KnucklesFix, Link, Aspect, Interpolation, Native60, TvScale, ShadowScale, Scale }

internal sealed class ExtraPages
{
    internal readonly record struct AwardGroup(string Name, int Start, int Length, int Earned);

    private const int FIRST = 0, STEP = 1;
    private const string RESTORED = "Save data restored.";
    internal const int VISIBLE_ROWS = 5;
    private const string WRITE_ERROR = "Could not save this preference. Check file permissions.";
    private const string DLC_WRONG_GAME = "Choose the US DLC folder, not the game, update or another region.";
    private const string DLC_MISSING = "Choose the matching DLC title.tik when prompted. No changes saved.";
    private const string DLC_INVALID = "Cannot use this ticket. Choose title.tik from the matching US DLC.";
    private const string DLC_EMPTY = "This ticket has no DLC entries.";
    private const string DLC_INCOMPLETE = "Select the extracted DLC folder containing code, content and meta.";
    private const string DLC_LINKED = "Linked. Relaunch, select a save, then turn on Alternate Outfits.";
    private const string DLC_UNLINKED = "Folder unlinked. Automatic detection resumes next launch.";
    private const string AWARDS_CLEARED = "Achievements cleared. Your saves and backups are unchanged.";
    private const string AWARDS_EARNED = "Achievements earned by existing saves have been unlocked again.";
    internal const int AWARD_ROWS = 4;
    private static readonly Improvement[] WII_U_OPTIONS =
    [
        Improvement.TvScale, Improvement.ShadowScale, Improvement.Completion,
        Improvement.HubRun, Improvement.StageRun, Improvement.Language, Improvement.AddOn
    ];
    private static readonly Improvement[] HANDHELD_OPTIONS = [Improvement.Scale];
    private static readonly Improvement[] NATIVE_OPTION = [Improvement.Native60];
    private static readonly Improvement[] BASE_GAME_FIXES = [Improvement.KnucklesFix];
    private static readonly Improvement[] LOCAL_LINK = [Improvement.Link];

    private readonly Library _library;
    private readonly string? _folder;
    private readonly SaveBackups? _store;
    private readonly Action? _reset;
    private bool _awardError;
    internal readonly int GameIndex;
    internal readonly ExtraSection[] Sections;
    internal LyricProgress?[] Progress { get; private set; } = [];
    internal SaveBackup[] Backups { get; private set; } = [];
    internal bool Confirming { get; private set; }
    internal bool Accept { get; set; }
    internal int Section { get; private set; }
    internal int Row { get; private set; }
    internal string? Message { get; private set; }
    internal ExtraSection Current => Sections[Section];
    internal LyricProgress? File => Progress[Row];
    internal readonly Improvement[] Items;
    internal readonly int[] VisibleOffsets;
    internal bool CanScroll => Items.Length > VISIBLE_ROWS;
    internal int ScrollTop { get; private set; }
    internal Improvement Item => Items[Row];
    internal bool AddOn { get; private set; }
    internal ImprovementValues Values { get; private set; }
    internal LyricAwards Awards { get; private set; }
    internal AwardGroup[] AwardGroups { get; private set; } = [];
    internal string[] AwardDetails { get; private set; } = [];
    internal Achievement[] Catalog { get; private set; } = [];
    internal bool Handheld => !Game.All[GameIndex].WiiU;
    internal bool Fire => Handheld && !Crystal;
    internal bool Crystal => Game.All[GameIndex].Id == MenuPipe.CRYSTAL;
    internal int EarnedCount { get; private set; }
    internal bool[] Earned { get; private set; } = [];
    private bool _hasCounters;
    internal bool Browsing => Current == ExtraSection.Achievements && Catalog.Length > FIRST;
    internal bool HasAwards => _awardError || EarnedCount > FIRST || _hasCounters;
    internal bool CanClear => Browsing && HasAwards && Row == Catalog.Length;
    private int _awardLength => Catalog.Length + (HasAwards ? STEP : FIRST);
    internal AwardGroup ActiveGroup => AwardGroups.Last(group => group.Start <= ScrollTop);
    internal static readonly RoomAction[] ROOM_ACTIONS = Enum.GetValues<RoomAction>();
    internal RoomAction Room => ROOM_ACTIONS[Row];
    internal bool Actionable => Current == ExtraSection.Online
        ? CanPlay(Room)
        : CanRestore || Browsing || Current == ExtraSection.Improvement && !Locked(Item);
    internal bool NeedsBuild { get; set; }
    internal bool CanPlay(RoomAction room) => Bound && (room == RoomAction.Local || !NeedsBuild);
    internal bool Locked(Improvement item) => item == Improvement.Interpolation
        ? Values.Native60
        : MovementReward.For(item)?.Locked(Awards) == true;
    internal bool Bound => _folder != null;
    internal bool CanRestore => Current == ExtraSection.Backups && Row < Backups.Length && !Backups[Row].Current;

    internal ExtraPages(int gameIndex, string? folder, SaveBackups? store, Action? reset, Library library,
        int version = WiiUContent.BASE_VERSION, bool inGame = false)
    {
        GameIndex = gameIndex;
        _library = library;
        _folder = folder;
        _store = store;
        _reset = reset;
        var game = Game.All[gameIndex];
        var original = game.WiiU && version == WiiUContent.BASE_VERSION;
        AddOn = game.WiiU && library.AddOn.Folder != null;
        Values = new(Accurate: game.WiiU && library.AccurateCompletion, KnucklesFix: original && library.KnucklesFix,
            Native60: original && library.Native60, Language: game.WiiU ? library.Language : Wiiu.LyricLanguage.English);
        Items = _Items(game, original);
        VisibleOffsets = Enumerable.Range(FIRST, Math.Min(Items.Length, VISIBLE_ROWS)).ToArray();
        ExtraSection[] online = inGame || MobileHost.Active ? [] : [ExtraSection.Online];
        Sections = game.WiiU
            ? [ExtraSection.Progress, ExtraSection.Backups, ExtraSection.Improvement, ExtraSection.Guide, .. online, ExtraSection.Achievements]
            : [ExtraSection.Guide, ExtraSection.Backups, ExtraSection.Improvement, ExtraSection.Achievements];
        _Read();
        _Reset();
    }

    private static Improvement[] _Items(Game game, bool original)
    {
        var link = OperatingSystem.IsWindows() && game.Id is MenuPipe.LYRIC or MenuPipe.CRYSTAL;
        return
        [
            Improvement.Mute, Improvement.Pause, Improvement.Music, Improvement.Reduction,
            Improvement.Aspect, Improvement.Interpolation,
            .. original ? NATIVE_OPTION : [],
            .. game.WiiU ? WII_U_OPTIONS : HANDHELD_OPTIONS,
            .. original ? BASE_GAME_FIXES : [],
            .. link ? LOCAL_LINK : []
        ];
    }

    private void _Read(bool clear = false)
    {
        if (Handheld)
        {
            if (Fire)
            {
                var data = FireProgress.Awards(_folder);
                _ReadHandheld(HandheldSet.FIRE, data.Earned, data.Details, clear);
            }
            else
            {
                var data = CrystalProgress.Awards(_folder);
                _ReadHandheld(HandheldSet.CRYSTAL, data.Earned, data.Details, clear);
            }

            return;
        }

        Progress = LyricProgress.Slots(_folder);
        _awardError = !_library.RecordAwards(Progress, clear);
        var lyric = _library.Achievements;
        _hasCounters = lyric.Bounces > FIRST;
        AwardDetails = LyricAchievement.All.Select(a => lyric.Detail(a.Id, Progress)).ToArray();
        _LoadAchievements(LyricAchievement.All, lyric.Has);
        var movement = _library.Movement;
        Awards = movement.Awards;
        Values = Values with { FasterHub = movement.Hub, FasterStage = movement.Stage };
    }

    private void _ReadHandheld(HandheldSet set, int[] earned, string[] details, bool clear)
    {
        _awardError = !_library.RecordHandheld(set, earned, clear, out var record);
        AwardDetails = details;
        AwardDetails[set.Completion - STEP] = record.Progress;
        _LoadAchievements(set.Items, record.Has);
    }

    private void _LoadAchievements(Achievement[] items, Func<int, bool> has)
    {
        Catalog = items;
        Earned = items.Select(a => has(a.Id)).ToArray();
        EarnedCount = Earned.Count(value => value);
        AwardGroups = items.GroupBy(a => a.Category).Select(group =>
            new AwardGroup(group.Key, group.First().Id - STEP, group.Count(), group.Count(a => has(a.Id)))).ToArray();
    }

    private void _Reset()
    {
        Row = FIRST;
        if (Current == ExtraSection.Progress) Row = Math.Max(FIRST, Array.FindIndex(Progress, value => value != null));
        Message = null;
        ScrollTop = FIRST;
        if (Current == ExtraSection.Achievements && _awardError) Message = WRITE_ERROR;
        if (Current == ExtraSection.Improvement)
        {
            Values = Values with
            {
                Quick = _library.QuickLink,
                Music = _library.Music,
                Muted = _library.MuteInBackground,
                Paused = _library.PauseInBackground
            };
        }

        if (Current != ExtraSection.Backups) return;

        Backups = _store?.List() ?? [];
        Message = _store?.Error;
    }

    internal AddOnStatus SetAddOn(string? folder, string? ticket)
    {
        var status = folder == null ? AddOnStatus.NotFound : LyricAddOn.Inspect(folder, ticket);
        if (folder != null && status != AddOnStatus.Loaded)
        {
            Message = status switch
            {
                AddOnStatus.WrongGame => DLC_WRONG_GAME,
                AddOnStatus.MissingTicket => DLC_MISSING,
                AddOnStatus.InvalidTicket => DLC_INVALID,
                AddOnStatus.NoEntries => DLC_EMPTY,
                _ => DLC_INCOMPLETE
            };
            return status;
        }

        try
        {
            _library.SaveAddOn(folder, ticket);
            AddOn = folder != null;
            _reset?.Invoke();
            Message = AddOn ? DLC_LINKED : DLC_UNLINKED;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Message = WRITE_ERROR; }

        return status;
    }

    private void _Toggle()
    {
        if (Locked(Item)) return;

        try
        {
            var changed = Values.Apply(Item, _library);
            Message = null;
            if (changed == Values) return;

            Values = changed;
            if (Item is Improvement.Language or Improvement.HubRun or Improvement.StageRun
                or Improvement.Completion or Improvement.KnucklesFix or Improvement.Native60)
                _reset?.Invoke();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Message = WRITE_ERROR; }
    }

    internal static void ClearRoom(IDictionary<string, string?> environment)
    {
        environment.Remove(Wiiu.LanRoom.HOST);
        environment.Remove(Wiiu.LanRoom.JOIN);
    }

    internal bool ConfigureRoom(IDictionary<string, string?> environment, Func<string?> clipboard)
    {
        ClearRoom(environment);
        if (Current != ExtraSection.Online || !Actionable) return false;

        if (Room == RoomAction.Create) environment[Wiiu.LanRoom.HOST] = Wiiu.LanRoom.ENABLED;
        else if (Room == RoomAction.Join)
        {
            var code = clipboard()?.Trim();
            if (!Wiiu.LanRoom.ValidInvite(code)) return false;

            environment[Wiiu.LanRoom.JOIN] = code;
        }

        return true;
    }

    internal void Select(int index)
    {
        if (Confirming) return;

        Section = index;
        _Reset();
    }

    internal void SelectRow(int row)
    {
        if (Confirming) return;

        Row = row;
        if (Browsing)
        {
            if (!_awardError) Message = null;
            if (CanClear) return;

            var group = AwardGroups.Last(item => item.Start <= Row);
            int first = Math.Max(group.Start, Row - AWARD_ROWS + STEP);
            int last = Math.Min(Row, group.Start + group.Length - AWARD_ROWS);
            ScrollTop = Math.Clamp(ScrollTop, first, last);
            return;
        }

        if (Current != ExtraSection.Improvement) return;

        Message = null;
        ScrollTop = Math.Clamp(ScrollTop, Row - VISIBLE_ROWS + STEP, Row);
    }

    internal void Scroll(int lines)
    {
        if (Confirming) return;

        if (Browsing)
        {
            SelectRow(Row + Math.Clamp(lines, -Row, _awardLength - STEP - Row));
            return;
        }

        if (Current != ExtraSection.Improvement || !CanScroll) return;

        ScrollTop += Math.Clamp(lines, -ScrollTop, Items.Length - VISIBLE_ROWS - ScrollTop);
        Row = Math.Clamp(Row, ScrollTop, ScrollTop + VISIBLE_ROWS - STEP);
        Message = null;
    }

    internal void Resolve(bool confirm)
    {
        Confirming = false;
        if (!confirm || !Accept) return;

        if (CanClear)
        {
            _Read(clear: true);
            SelectRow(FIRST);
            if (!_awardError) _reset?.Invoke();
            Message = _awardError
                ? WRITE_ERROR
                : HasAwards
                    ? AWARDS_EARNED
                    : AWARDS_CLEARED;
            return;
        }

        if (!CanRestore || _store == null) return;

        _reset?.Invoke();
        var error = _store.Restore(Backups[Row]);
        _Read();
        _Reset();
        Message = error ?? RESTORED;
    }

    internal void Move(int delta, bool vertical, bool horizontal, bool confirm)
    {
        var length = Current switch
        {
            ExtraSection.Progress => Progress.Length,
            ExtraSection.Backups => Backups.Length,
            ExtraSection.Improvement => Items.Length,
            ExtraSection.Achievements when Browsing => _awardLength,
            ExtraSection.Online => ROOM_ACTIONS.Length,
            _ => FIRST
        };
        if (horizontal) Select((Section + delta + Sections.Length) % Sections.Length);
        else if (vertical && length > FIRST) SelectRow((Row + delta + length) % length);
        else if (confirm && Current == ExtraSection.Improvement) _Toggle();
        else if (confirm && (CanRestore || CanClear))
        {
            Accept = false;
            Confirming = true;
        }
        else if (confirm && Browsing)
        {
            var group = ActiveGroup;
            SelectRow((group.Start + group.Length) % Catalog.Length);
        }
    }
}
