using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Boom.Launcher;

internal static class AndroidHost
{
    internal const string IMPORT = "Import this game with tools/install-android-game.ps1.";
    private const int SUCCESS = 0;
    private const char SEPARATOR = '\n';

    internal static string Arguments(ProcessStartInfo info)
    {
        if (info.ArgumentList.Any(item => item.Contains(SEPARATOR))) throw new InvalidOperationException(IMPORT);

        return string.Join(SEPARATOR, info.ArgumentList);
    }

    [DllImport("main", EntryPoint = "boomStart")]
    private static extern int _Start(string id, string workingDirectory, string arguments);

    internal static bool Launch(Game game, ProcessStartInfo info) =>
        _Start(game.Id, info.WorkingDirectory, Arguments(info)) == SUCCESS;
}
