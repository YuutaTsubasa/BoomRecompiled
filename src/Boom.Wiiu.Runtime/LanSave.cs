namespace Boom.Wiiu;

internal sealed class LanSave : IDisposable
{
    private const string PREFIX = "Boom-LAN-", PARENT = "..";
    private const char DIRECTORY = '/', WINDOWS_DIRECTORY = '\\', VOLUME = ':';
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory(PREFIX);
    internal string Root => _folder.FullName;

    internal string? Resolve(string relative)
    {
        if (relative.Contains(VOLUME) || Path.IsPathRooted(relative) ||
            relative.Split(DIRECTORY, WINDOWS_DIRECTORY).Contains(PARENT)) return null;

        return Path.Combine(Root, relative);
    }

    public void Dispose()
    {
        try
        {
            _folder.EnumerateFiles().ToList().ForEach(file => file.Delete());
            _folder.Delete();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write(CLEANUP_FAILED);
        }
    }

    private const string CLEANUP_FAILED = "[lan] Temporary session files could not be removed.";
}
