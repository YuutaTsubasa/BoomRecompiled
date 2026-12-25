using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Boom.Launcher;

internal static class AndroidHost
{
    private const string HOST = "BOOM_ANDROID", ENABLED = "1", DISC = "image.wux", CARD = "image.cci";
    internal const string IMPORT = "Import this game with tools/install-android-game.ps1.";
    private const int SUCCESS = 0;
    private const char SEPARATOR = '\n';

    internal static bool Active => OperatingSystem.IsAndroid() || Environment.GetEnvironmentVariable(HOST) == ENABLED;

    internal static GameFiles Imported(string work, Game game)
    {
        var files = GameFiles.FromImage(game, Path.Combine(work, game.Id, game.WiiU ? DISC : CARD));
        if (!File.Exists(files.Image) || game.WiiU && (files.DiscKey == null || files.CommonKey == null))
            throw new InvalidOperationException(IMPORT);

        return files;
    }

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
