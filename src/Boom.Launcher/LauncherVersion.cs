namespace Boom.Launcher;

internal static class LauncherVersion
{
    private const string VERSION = "0.1.13";

    internal static Version Current { get; } = new(VERSION);
}
