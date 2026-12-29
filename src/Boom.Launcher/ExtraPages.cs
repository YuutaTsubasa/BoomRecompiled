using Boom.Formats.Wiiu;

namespace Boom.Launcher;

internal enum ExtraSection { Progress, Guide, Backups, Improvement, Achievements }

internal enum Improvement { Mute, Pause, Completion, HubRun, StageRun, AddOn, GameUpdate, KnucklesFix, Link, Aspect, Interpolation, TvScale, ShadowScale, Scale }

internal sealed class ExtraPages
{
    private const int FIRST = 0, FIRST_SLOT = 1, STEP = 1;
    private const string RESTORED = "Save data restored.";
    internal const int VISIBLE_ROWS = 5;
    private const string WRITE_ERROR = "Could not save this preference. Check file permissions.";
    private readonly Library _library;
    private readonly string? _folder;
    private readonly SaveBackups? _store;
    private readonly Action? _reset;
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
    internal bool Updated { get; }
    internal RunSpeed FasterHub { get; private set; }
    internal RunSpeed FasterStage { get; private set; }
    internal bool KnucklesFix { get; private set; }
    internal bool Accurate { get; private set; }
    internal bool Quick { get; private set; }
    internal bool Muted { get; private set; }
    internal bool Paused { get; private set; }
    internal bool Actionable => CanRestore || Current == ExtraSection.Improvement;
    internal bool Bound => _folder != null;
    internal bool CanRestore => Current == ExtraSection.Backups && Row < Backups.Length && !Backups[Row].Current;

    internal ExtraPages(int gameIndex, string? folder, SaveBackups? store, Action? reset, Library library,
        int version = WiiUContent.BASE_VERSION)
    {
        GameIndex = gameIndex;
        _library = library;
        _folder = folder;
        _store = store;
        _reset = reset;
        AddOn = Game.All[gameIndex].WiiU && library.AddOn.Folder != null;
        Updated = Game.All[gameIndex].WiiU && version == WiiUContent.PATCH_VERSION;
        FasterHub = Game.All[gameIndex].WiiU ? library.FasterHub : RunSpeed.Off;
        FasterStage = Game.All[gameIndex].WiiU ? library.FasterStage : RunSpeed.Off;
        Accurate = Game.All[gameIndex].WiiU && library.AccurateCompletion;
        Items = Game.All[gameIndex].WiiU
            ? [Improvement.Mute, Improvement.Pause, Improvement.Aspect, Improvement.Interpolation,
                Improvement.TvScale, Improvement.ShadowScale, Improvement.Completion, Improvement.HubRun,
                Improvement.StageRun, Improvement.AddOn, Improvement.GameUpdate]
            : [Improvement.Mute, Improvement.Pause, Improvement.Aspect, Improvement.Interpolation,
                Improvement.Scale];
        if (Updated) Items = Items.Where(item => item is not (Improvement.HubRun or Improvement.StageRun)).ToArray();
        else if (Game.All[gameIndex].WiiU)
        {
            Items = [.. Items, Improvement.KnucklesFix];
            KnucklesFix = library.KnucklesFix;
        }

        if (OperatingSystem.IsWindows() && Game.All[gameIndex].Id is MenuPipe.LYRIC or MenuPipe.CRYSTAL)
            Items = [.. Items, Improvement.Link];
        VisibleOffsets = Enumerable.Range(FIRST, Math.Min(Items.Length, VISIBLE_ROWS)).ToArray();
        Sections = Game.All[gameIndex].WiiU
            ? [ExtraSection.Progress, ExtraSection.Backups, ExtraSection.Improvement, ExtraSection.Guide, ExtraSection.Achievements]
            : [ExtraSection.Guide, ExtraSection.Backups, ExtraSection.Improvement, ExtraSection.Achievements];
        _Read();
        _Reset();
    }

    private void _Read()
    {
        if (!Game.All[GameIndex].WiiU) return;

        Progress = Enumerable.Range(FIRST_SLOT, LyricProgress.FILE_COUNT)
            .Select(slot => _folder == null ? null : LyricProgress.Read(_folder, slot)).ToArray();
    }

    private void _Reset()
    {
        Row = FIRST;
        if (Current == ExtraSection.Progress) Row = Math.Max(FIRST, Array.FindIndex(Progress, value => value != null));
        Message = null;
        ScrollTop = FIRST;
        if (Current == ExtraSection.Improvement)
        {
            Quick = _library.QuickLink;
            Muted = _library.MuteInBackground;
            Paused = _library.PauseInBackground;
        }

        if (Current != ExtraSection.Backups) return;

        Backups = _store?.List() ?? [];
        Message = _store?.Error;
    }

    internal AddOnStatus SetAddOn(string? folder, string? ticket)
    {
        const string wrongGame = "Choose the US DLC folder, not the game, update or another region.";
        const string missing = "Choose the matching DLC title.tik when prompted. No changes saved.";
        const string invalid = "Cannot use this ticket. Choose title.tik from the matching US DLC.";
        const string empty = "This ticket has no DLC entries.";
        const string incomplete = "Select the extracted DLC folder containing code, content and meta.";
        const string linked = "Linked. Relaunch, select a save, then turn on Alternate Outfits.";
        const string unlinked = "Folder unlinked. Automatic detection resumes next launch.";
        var status = folder == null ? AddOnStatus.NotFound : LyricAddOn.Inspect(folder, ticket);
        if (folder != null && status != AddOnStatus.Loaded)
        {
            Message = status switch
            {
                AddOnStatus.WrongGame => wrongGame,
                AddOnStatus.MissingTicket => missing,
                AddOnStatus.InvalidTicket => invalid,
                AddOnStatus.NoEntries => empty,
                _ => incomplete
            };
            return status;
        }

        try
        {
            _library.SaveAddOn(folder, ticket);
            AddOn = folder != null;
            _reset?.Invoke();
            Message = AddOn ? linked : unlinked;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Message = WRITE_ERROR; }

        return status;
    }

    private void _CycleSpeed()
    {
        if (Item == Improvement.HubRun)
        {
            var next = FasterHub.Next();
            _library.SaveFasterHub(next);
            FasterHub = next;
        }
        else
        {
            var next = FasterStage.Next();
            _library.SaveFasterStage(next);
            FasterStage = next;
        }

        _reset?.Invoke();
    }

    private void _Toggle()
    {
        try
        {
            if (Item is Improvement.HubRun or Improvement.StageRun) _CycleSpeed();
            else if (Item == Improvement.KnucklesFix)
            {
                _library.SaveKnucklesFix(!KnucklesFix);
                KnucklesFix = !KnucklesFix;
                _reset?.Invoke();
            }
            else if (Item == Improvement.Completion)
            {
                _library.SaveAccurateCompletion(!Accurate);
                Accurate = !Accurate;
                _reset?.Invoke();
            }
            else if (Item == Improvement.Link)
            {
                _library.SaveQuickLink(!Quick);
                Quick = !Quick;
            }
            else if (Item == Improvement.Mute)
            {
                _library.SaveMuteInBackground(!Muted);
                Muted = !Muted;
            }
            else if (Item == Improvement.Pause)
            {
                _library.SavePauseInBackground(!Paused);
                Paused = !Paused;
            }

            Message = null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Message = WRITE_ERROR; }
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
        if (!confirm || !Accept || !CanRestore || _store == null) return;

        _reset?.Invoke();
        var error = _store.Restore(Backups[Row]);
        _Read();
        _Reset();
        Message = error ?? RESTORED;
    }

    internal void Move(int delta, bool vertical, bool horizontal, bool confirm)
    {
        int length = Current switch
        {
            ExtraSection.Progress => Progress.Length,
            ExtraSection.Backups => Backups.Length,
            ExtraSection.Improvement => Items.Length,
            _ => FIRST
        };
        if (horizontal) Select((Section + delta + Sections.Length) % Sections.Length);
        else if (vertical && length > FIRST) SelectRow((Row + delta + length) % length);
        else if (confirm && Current == ExtraSection.Improvement) _Toggle();
        else if (confirm && CanRestore)
        {
            Accept = false;
            Confirming = true;
        }
    }
}
