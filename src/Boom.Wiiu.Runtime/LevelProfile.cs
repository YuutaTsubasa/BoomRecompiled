using System.Runtime;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;

namespace Boom.Wiiu;

internal static class LevelProfile
{
    private const string APPLICATION = "BoomRecompiled", WORK = "__work__", GAME = "rol";
    private const string DIRECTORY = "jit", EXTENSION = ".jit";
    private const int MIN_PROCESSORS = 4;

    internal static void Start(string level)
    {
        if (!RuntimeFeature.IsDynamicCodeCompiled || Environment.ProcessorCount < MIN_PROCESSORS ||
            !(OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())) return;

        var local = OperatingSystem.IsMacOS();
        var root = local ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) : AppContext.BaseDirectory;
        if (string.IsNullOrEmpty(root)) return;

        var game = Path.Combine(local ? Path.Combine(root, APPLICATION) : root, WORK, GAME);
        TryStart(Path.Combine(game, DIRECTORY), level, ProfileOptimization.SetProfileRoot, ProfileOptimization.StartProfile);
    }

    internal static void TryStart(string directory, string level, Action<string> setRoot, Action<string> start)
    {
        try
        {
            var name = SHA256.HashData(Encoding.UTF8.GetBytes(level.ToUpperInvariant()));
            setRoot(Directory.CreateDirectory(directory).FullName);
            start(Convert.ToHexString(name) + EXTENSION);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException)
        {
            return;
        }
    }
}
