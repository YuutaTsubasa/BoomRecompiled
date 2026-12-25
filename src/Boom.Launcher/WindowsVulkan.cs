using System.Security.Cryptography;

namespace Boom.Launcher;

internal static class WindowsVulkan
{
    private const string FOLDER = "Vulkan", SHADERC = "shaderc_shared.dll";
    private const string INSTALL_FAILED = "Couldn't update the Vulkan files. Close the game and check folder permissions.";

    internal static bool Installed(string bin, Game game) =>
        File.Exists(Path.Combine(bin, game.VulkanModule)) && File.Exists(Path.Combine(bin, SHADERC));

    internal static string? Bundle(string appDirectory, Game game)
    {
        var path = Path.Combine(appDirectory, FOLDER);
        return Library.NativePlatform && Installed(path, game) ? path : null;
    }

    internal static void Deploy(string bundle, string bin, Game game)
    {
        try
        {
            _DeployNative(bundle, bin, SHADERC);
            _DeployNative(bundle, bin, game.VulkanModule);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException(INSTALL_FAILED, ex);
        }
    }

    private static void _DeployNative(string bundle, string bin, string name)
    {
        var source = Path.Combine(bundle, name);
        var target = Path.Combine(bin, name);
        if (File.Exists(target))
        {
            using var original = File.OpenRead(source);
            using var local = File.OpenRead(target);
            if (original.Length == local.Length && SHA256.HashData(original).AsSpan().SequenceEqual(SHA256.HashData(local))) return;
        }

        var temp = Path.Combine(bin, Path.GetRandomFileName());
        File.Copy(source, temp);
        try { File.Move(temp, target, true); }
        finally { File.Delete(temp); }
    }
}
