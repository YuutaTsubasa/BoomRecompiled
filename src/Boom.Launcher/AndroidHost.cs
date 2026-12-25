using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Boom.Launcher;

internal static class AndroidHost
{
    internal const string IMPORT = "Import this game with tools/install-android-game.ps1.";
    private const string PREVIEW_IMPORT = "Select the .boomimport file from your computer.";
    private const string PICKER_ERROR = "Could not open the Android file picker.";
    private const string IMPORT_ERROR = "Import failed. Check the game, file and free space.";
    private const string CODE_ERROR = "Cannot verify import. Check the code and file permissions.";
    private const int WAITING = 0, IMPORTED = 1, CANCELLED = 2, WRONG_CODE = 4;
    private const string IMPORTS = "imports", ACTIVE = "active", FIRST = "a", SECOND = "b";
    private const string WORK = "__work__";
    internal static string ImportMessage => Directory.Exists(Path.Combine(WORK, IMPORTS)) ? PREVIEW_IMPORT : IMPORT;
    internal static bool HasPicker => MobileHost.Android && Directory.Exists(Path.Combine(WORK, IMPORTS));

    [DllImport("main", EntryPoint = "boomImport")]
    private static extern int _Import(string? id);

    internal static void BeginImport(Game game)
    {
        if (!HasPicker || _Import(game.Id) != WAITING) throw new InvalidOperationException(PICKER_ERROR);
    }

    internal static bool PollImport(out bool imported, out string? error)
    {
        var state = _Import(null);
        imported = state == IMPORTED;
        error = state switch
        {
            WAITING or IMPORTED or CANCELLED => null,
            WRONG_CODE => CODE_ERROR,
            _ => IMPORT_ERROR
        };
        return state != WAITING;
    }

    internal static string GameDirectory(string work, string id)
    {
        var imports = Path.Combine(work, IMPORTS);
        if (!Directory.Exists(imports)) return Path.Combine(work, id);

        var game = Path.Combine(imports, id);
        var marker = Path.Combine(game, ACTIVE);
        if (!File.Exists(marker)) throw new InvalidOperationException(PREVIEW_IMPORT);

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
