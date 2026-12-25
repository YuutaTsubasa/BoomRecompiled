using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Boom.Launcher;

internal static class AndroidHost
{
    internal const string IMPORT = "Import this game with tools/install-android-game.ps1.";
    private const string PREVIEW_IMPORT = "Use tools/install-android-game.ps1 with -Preview.";
    private const string IMPORTS = "imports", ACTIVE = "active", FIRST = "a", SECOND = "b";
    private const string WORK = "__work__";
    internal static string ImportMessage => Directory.Exists(Path.Combine(WORK, IMPORTS)) ? PREVIEW_IMPORT : IMPORT;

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
