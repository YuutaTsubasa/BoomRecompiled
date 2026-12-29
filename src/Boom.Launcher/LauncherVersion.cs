namespace Boom.Launcher;

internal static class LauncherVersion
{
    private const string VERSION = "0.1.10";

    internal static Version Current { get; } = new(VERSION);
}
