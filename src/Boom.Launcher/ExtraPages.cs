namespace Boom.Launcher;

internal enum ExtraSection { Progress, Guide, Backups, Options, Achievements }

internal sealed class ExtraPages
{
    private const int FIRST = 0, FIRST_SLOT = 1;
    private const string RESTORED = "Save data restored.";
    private const int OPTIONS = 2;
    private const string WRITE_ERROR = "Could not save this preference. Check file permissions.";
    private readonly Library _library;
    private readonly Action<Game, Achievements>? _notify;
    internal Achievements Awards { get; private set; }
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
    internal bool[] Options { get; private set; } = [];
    internal bool Actionable => CanRestore || Current == ExtraSection.Options;
    internal bool Bound => _folder != null;
    internal bool CanRestore => Current == ExtraSection.Backups && Row < Backups.Length && !Backups[Row].Current;

    internal ExtraPages(int gameIndex, string? folder, SaveBackups? store, Action? reset, Library library, Action<Game, Achievements>? notify = null)
    {
        GameIndex = gameIndex;
        _notify = notify;
        _library = library;
        _folder = folder;
        _store = store;
        _reset = reset;
        Sections = Game.All[gameIndex].WiiU
            ? [ExtraSection.Progress, ExtraSection.Achievements, ExtraSection.Backups, ExtraSection.Options, ExtraSection.Guide]
            : [ExtraSection.Achievements, ExtraSection.Backups, ExtraSection.Options, ExtraSection.Guide];
        _Read();
        _Reset();
    }

    private void _Read()
    {
        var game = Game.All[GameIndex];
        if (game.WiiU)
            Progress = Enumerable.Range(FIRST_SLOT, LyricProgress.FILE_COUNT)
                .Select(slot => _folder == null ? null : LyricProgress.Read(_folder, slot)).ToArray();
        Awards = _library.RecordProgress(game, Achievements.Highest(game, _folder, Progress));
        _notify?.Invoke(game, Awards);
    }

    private void _Reset()
    {
        Row = FIRST;
        if (Current == ExtraSection.Progress) Row = Math.Max(FIRST, Array.FindIndex(Progress, value => value != null));
        Message = null;
        if (Current == ExtraSection.Options) Options = [_library.MuteInBackground, _library.PauseInBackground];
        if (Current != ExtraSection.Backups) return;

        Backups = _store?.List() ?? [];
        Message = _store?.Error;
    }

    private void _Toggle()
    {
        try
        {
            if (Row == FIRST) _library.SaveMuteInBackground(!Options[Row]);
            else _library.SavePauseInBackground(!Options[Row]);
            Options[Row] = !Options[Row];
            Message = null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Message = WRITE_ERROR; }
    }

    internal void Select(int index)
    {
        Section = index;
        _Reset();
    }

    internal void SelectRow(int row) => Row = row;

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
            ExtraSection.Options => OPTIONS,
            _ => FIRST
        };
        if (horizontal) Select((Section + delta + Sections.Length) % Sections.Length);
        else if (vertical && length > FIRST) Row = (Row + delta + length) % length;
        else if (confirm && Current == ExtraSection.Options) _Toggle();
        else if (confirm && CanRestore)
        {
            Accept = false;
            Confirming = true;
        }
    }
}
