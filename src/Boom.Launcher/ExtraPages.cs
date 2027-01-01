using Boom.Formats.Wiiu;

namespace Boom.Launcher;

internal enum RoomAction { Local, Create, Join }

internal enum ExtraSection { Progress, Guide, Backups, Improvement, Achievements, Online }

internal enum Improvement { Mute, Pause, Completion, HubRun, StageRun, AddOn, KnucklesFix, Link, Aspect, Interpolation, Native60, TvScale, ShadowScale, Scale }

internal sealed class ExtraPages
{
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
    private static readonly Improvement[] WII_U_OPTIONS =
    [
        Improvement.TvScale, Improvement.ShadowScale, Improvement.Completion,
        Improvement.HubRun, Improvement.StageRun, Improvement.AddOn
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
    internal bool CanClear => Current == ExtraSection.Achievements && Awards != LyricAwards.None;
    internal static readonly RoomAction[] ROOM_ACTIONS = Enum.GetValues<RoomAction>();
    internal RoomAction Room => ROOM_ACTIONS[Row];
    internal bool Actionable => Current == ExtraSection.Online
        ? CanPlay(Room)
        : CanRestore || CanClear || Current == ExtraSection.Improvement && !Locked(Item);
    internal bool CanPlay(RoomAction room) => room == RoomAction.Join || Bound;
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
            Native60: original && library.Native60);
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
            Improvement.Mute, Improvement.Pause, Improvement.Aspect, Improvement.Interpolation,
            .. original ? NATIVE_OPTION : [],
            .. game.WiiU ? WII_U_OPTIONS : HANDHELD_OPTIONS,
            .. original ? BASE_GAME_FIXES : [],
            .. link ? LOCAL_LINK : []
        ];
    }

    private void _Read(bool clear = false)
    {
        if (!Game.All[GameIndex].WiiU) return;

        Progress = LyricProgress.Slots(_folder);
        _awardError = !_library.RecordAwards(Progress, clear);
        var movement = _library.Movement;
        Awards = movement.Awards;
        Values = Values with { FasterHub = movement.Hub, FasterStage = movement.Stage };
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
            if (Item is Improvement.HubRun or Improvement.StageRun or Improvement.Completion or Improvement.KnucklesFix or Improvement.Native60)
                _reset?.Invoke();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Message = WRITE_ERROR; }
    }

    internal bool ConfigureRoom(IDictionary<string, string?> environment)
    {
        const string setting = "BOOM_REMOTE_PLAY", open = "BOOM_REMOTE_OPEN", port = "7845", enabled = "1";
        if (Current != ExtraSection.Online || Room == RoomAction.Join || !Actionable) return false;

        if (Room == RoomAction.Local)
        {
            environment.Remove(open);
            return environment.Remove(setting);
        }

        environment[setting] = port;
        environment[open] = enabled;
        return true;
    }

    internal void Select(int index)
    {
        Section = index;
        _Reset();
    }

    internal void SelectRow(int row)
    {
        Row = row;
        if (Current != ExtraSection.Improvement) return;

        Message = null;
        ScrollTop = Math.Clamp(ScrollTop, Row - VISIBLE_ROWS + STEP, Row);
    }

    internal void Scroll(int lines)
    {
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
            if (!_awardError) _reset?.Invoke();
            Message = _awardError
                ? WRITE_ERROR
                : Awards == LyricAwards.None
                    ? AWARDS_CLEARED
                    : AWARDS_EARNED;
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
    }
}
