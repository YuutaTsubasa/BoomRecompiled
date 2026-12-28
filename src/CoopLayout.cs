namespace Boom;

internal sealed class CoopLayout(string? controlPath)
{
    private const string EXTENSION = ".2p.layout", TEMP = ".tmp";
    private readonly string? _file = Path.ChangeExtension(controlPath, EXTENSION);
    private (ScreenMode Mode, bool Expanded) _solo;
    internal bool Active { get; private set; }

    internal (ScreenMode Mode, bool Expanded) Update(bool joined, ScreenMode mode, bool expanded)
    {
        if (Active == joined) return (mode, expanded);

        Active = joined;
        if (!joined) return _solo;

        _solo = (mode, expanded);
        var fallback = mode == ScreenMode.Single ? ScreenMode.SideBySide : mode;
        try
        {
            if (_file != null && File.Exists(_file))
                return (ScreenLayout.Parse(File.ReadAllText(_file), fallback), false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }

        return (fallback, false);
    }

    internal bool Save(ScreenMode mode)
    {
        if (_file == null) return false;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllText(_file + TEMP, mode.ToString());
            File.Move(_file + TEMP, _file, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
}
