using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Boom.Launcher;

internal static class AndroidHost
{
    private sealed class AndroidPreparation : IDisposable
    {
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _job;
        private string? _progress;

        internal AndroidPreparation(string id, string folder) => _job = Task.Run(() =>
        {
            try
            {
                MobilePreparation.Prepare(id, folder, message => Interlocked.Exchange(ref _progress, message), _stop.Token);
            }
            catch (OperationCanceledException) { Failure = PREPARE_ERROR; }
            catch (Exception ex)
            {
                Failure = ex is InvalidDataException ? ex.Message : PREPARE_ERROR;
            }
        });

        internal bool Finished => _job.IsCompleted;
        internal string? Failure { get; private set; }
        internal void Cancel() => _stop.Cancel();
        internal string? Update() => Interlocked.Exchange(ref _progress, null);
        public void Dispose() => _stop.Dispose();
    }

    internal const string IMPORT = "Import this game with tools/install-android-game.ps1.";
    private const string PREVIEW_IMPORT = "Select a supported game image or your own .boomimport file.";
    private const int PREPARE_A = 5, PREPARE_B = 6, STOPPING = 7;
    private const string DONE = "!done", FAIL = "!fail", CANCEL = "!cancel", UPDATE = "+";
    private const string PREPARE_ERROR = "Could not prepare this game. Check the image and free space.";
    private const string PICKER_ERROR = "Could not open the Android file picker.";
    private const string IMPORT_ERROR = "Import failed. Check the game, file and free space.";
    private const string CODE_ERROR = "Cannot verify import. Check the code and file permissions.";
    private const int WAITING = 0, IMPORTED = 1, CANCELLED = 2, WRONG_CODE = 4;
    private const string IMPORTS = "imports", ACTIVE = "active", FIRST = "a", SECOND = "b";
    private const string WORK = "__work__";
    private static AndroidPreparation? _preparation;
    private static string? _failure;
    internal static string ImportMessage => Directory.Exists(Path.Combine(WORK, IMPORTS)) ? PREVIEW_IMPORT : IMPORT;
    internal static bool HasPicker => MobileHost.Android && Directory.Exists(Path.Combine(WORK, IMPORTS));

    [DllImport("main", EntryPoint = "boomImport")]
    private static extern int _Import(string? id);

    internal static void BeginImport(Game game)
    {
        _failure = null;
        if (!HasPicker || _Import(game.Id) != WAITING) throw new InvalidOperationException(PICKER_ERROR);
    }

    private static int _Prepare(Game game, int state)
    {
        if (state == STOPPING && _preparation == null) return _Import(CANCEL);

        var slot = state == PREPARE_A ? FIRST : SECOND;
        _preparation ??= new AndroidPreparation(game.Id, Path.GetFullPath(Path.Combine(WORK, IMPORTS, game.Id, slot)));
        if (state == STOPPING) _preparation.Cancel();

        var progress = _preparation.Update();
        if (progress != null) _Import(UPDATE + progress);

        if (!_preparation.Finished) return WAITING;

        _failure = _preparation.Failure;
        _preparation.Dispose();
        _preparation = null;
        if (state == STOPPING) return _Import(CANCEL);

        return _Import(_failure == null ? DONE : FAIL);
    }

    internal static bool PollImport(Game game, out bool imported, out string? error)
    {
        var state = _Import(null);
        if (state is PREPARE_A or PREPARE_B or STOPPING) state = _Prepare(game, state);

        imported = state == IMPORTED;
        error = state switch
        {
            WAITING or IMPORTED or CANCELLED => null,
            WRONG_CODE => CODE_ERROR,
            _ => _failure ?? IMPORT_ERROR
        };
        return state != WAITING;
    }

    internal static string GameDirectory(string work, string id)
    {
        var game = Path.Combine(work, IMPORTS, id);
        var marker = Path.Combine(game, ACTIVE);
        if (!File.Exists(marker)) return Path.Combine(work, id);

        return Path.Combine(game, File.ReadAllText(marker).StartsWith(FIRST, StringComparison.Ordinal) ? FIRST : SECOND);
    }

    private const int SUCCESS = 0;
    private const char SEPARATOR = '\n';

    internal static string Arguments(ProcessStartInfo info)
    {
        if (info.ArgumentList.Any(item => item.Contains(SEPARATOR))) throw new InvalidOperationException(ImportMessage);

        return string.Join(SEPARATOR, info.ArgumentList);
    }

    [DllImport("main", EntryPoint = "boomStart")]
    private static extern int _Start(string id, string workingDirectory, string arguments);

    internal static bool Launch(Game game, ProcessStartInfo info) =>
        _Start(game.Id, info.WorkingDirectory, Arguments(info)) == SUCCESS;
}
