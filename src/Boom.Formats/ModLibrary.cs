namespace Boom.Formats;

public sealed class ModProvider(string id, string name, bool enabled)
{
    public string Id => id;
    public string Name => name;
    public bool Enabled => enabled;
}

public sealed class ModConflict(string path, IReadOnlyList<ModProvider> providers)
{
    public string Path => path;
    public IReadOnlyList<ModProvider> Providers => providers;
    public ModProvider? Winner => Providers.FirstOrDefault(provider => provider.Enabled);
}

public readonly record struct ModEntry(string Id, string Name, string Author, string Version, string Description,
    bool Enabled, int FileCount, IReadOnlyList<ModConflict> SharedFiles, string? Error)
{
    public int Conflicts => SharedFiles.Count;
}

public sealed partial class ModLibrary(string directory, string gameId)
{
    private readonly record struct Pack(ModEntry Entry, Dictionary<string, string> Files);
    private const string UNREADABLE = "Cannot read this mod.";
    public const string SETTING = "BOOM_MOD_DIRECTORY";
    private const string ORDER = ".order", REMOVED = ".removed", STAGING = ".install-";
    private const string MISSING = "The mod folder changed. Refresh the list.";
    private const string LYRIC = "rol", HANDHELD = "romfs", CONTENT = "content";
    private const char ON = '+', OFF = '-', DOT = '.';
    private const int FIRST = 0, PREFIX = 1, NONE = 0, SINGLE = 1, MAX_STATE = 1024 * 1024;
    private static readonly StringComparer PATHS = StringComparer.OrdinalIgnoreCase;
    private const StringComparison IGNORE_CASE = StringComparison.OrdinalIgnoreCase;
    public string Root { get; } = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
    private string Volume => gameId == LYRIC ? CONTENT : HANDHELD;
    private string OrderFile => Path.Combine(Root, ORDER);


    public static IReadOnlyDictionary<string, string> Active(string gameId)
    {
        var root = Environment.GetEnvironmentVariable(SETTING);
        return string.IsNullOrEmpty(root) ? new Dictionary<string, string>(PATHS) : new ModLibrary(root, gameId).Resolve();
    }

    public IReadOnlyDictionary<string, string> Resolve()
    {
        var files = new Dictionary<string, string>(PATHS);
        _Scan(true).ForEach(pack => pack.Files.ToList().ForEach(file => files.TryAdd(file.Key, file.Value)));
        return files;
    }

    public IReadOnlyList<ModEntry> List()
    {
        var packs = _Scan(false);
        var names = packs.CountBy(p => p.Entry.Name, PATHS).ToDictionary(PATHS);
        string Label(ModEntry entry) => names[entry.Name] > SINGLE ? entry.Id : entry.Name;

        var shared = packs.SelectMany(pack =>
        {
            var provider = new ModProvider(pack.Entry.Id, Label(pack.Entry), pack.Entry.Enabled);
            return pack.Files.Keys.Select(path => (Path: path, Provider: provider));
        }).GroupBy(item => item.Path, PATHS).Where(group => group.Count() > SINGLE)
            .OrderBy(group => group.Key, PATHS)
            .Select(group => new ModConflict(group.Key, group.Select(item => item.Provider).ToArray()))
            .SelectMany(file => file.Providers.Select(provider => (provider.Id, File: file)))
            .ToLookup(item => item.Id, item => item.File, PATHS);
        return packs.Select(pack => pack.Entry with
        {
            Name = Label(pack.Entry),
            SharedFiles = shared[pack.Entry.Id].ToArray()
        }).ToArray();
    }

    private List<Pack> _Scan(bool activeOnly)
    {
        if (!Directory.Exists(Root)) return [];

        _Check(Root);
        var order = _Order();
        if (activeOnly && order.Count == NONE) return [];

        var dirs = new DirectoryInfo(Root).EnumerateDirectories()
            .Where(dir => !dir.Name.StartsWith(DOT) && _Safe(dir.Name))
            .OrderBy(dir => dir.Name, PATHS).ThenBy(dir => dir.Name, StringComparer.Ordinal)
            .GroupBy(dir => dir.Name, PATHS).ToList();
        return dirs.Where(group => !activeOnly || order.GetValueOrDefault(group.Key).Enabled)
            .OrderBy(group => order.TryGetValue(group.Key, out var item) ? item.Rank : int.MaxValue)
            .Select(group => _Load(group.First(), order.GetValueOrDefault(group.Key).Enabled, group.Count() > SINGLE))
            .Where(pack => !activeOnly || pack.Entry.Enabled).ToList();
    }

    private Dictionary<string, (int Rank, bool Enabled)> _Order()
    {
        var order = new Dictionary<string, (int Rank, bool Enabled)>(PATHS);
        if (File.Exists(OrderFile))
        {
            _Check(OrderFile);
            if (new FileInfo(OrderFile).Length > MAX_STATE) throw new InvalidDataException(MISSING);

            Array.ForEach(File.ReadAllLines(OrderFile), line =>
            {
                if (line.Length > PREFIX && line[FIRST] is ON or OFF)
                    order.TryAdd(line[PREFIX..], (order.Count, line[FIRST] == ON));
            });
        }

        return order;
    }

    private Pack _Load(DirectoryInfo folder, bool enabled, bool duplicate)
    {
        try
        {
            if (duplicate) throw new InvalidDataException("Duplicate mod folder name.");

            return _Read(folder, enabled);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            var id = folder.Name;
            return new Pack(new ModEntry(id, id, string.Empty, string.Empty, string.Empty, false, NONE, [],
                ex is InvalidDataException ? ex.Message : UNREADABLE), new(PATHS));
        }
    }

    private static int _Index(List<ModEntry> entries, string id)
    {
        var index = entries.FindIndex(entry => entry.Id == id);
        return index < FIRST ? throw new IOException(MISSING) : index;
    }

    public void Toggle(string id)
    {
        var entries = List().ToList();
        var i = _Index(entries, id);
        if (entries[i].Error is { } error) throw new InvalidDataException(error);

        entries[i] = entries[i] with { Enabled = !entries[i].Enabled };
        _Save(entries);
    }

    public void Move(string id, int delta)
    {
        var entries = List().ToList();
        var i = _Index(entries, id);
        var target = Math.Clamp(i + Math.Sign(delta), FIRST, entries.Count - SINGLE);
        if (i == target) return;

        (entries[i], entries[target]) = (entries[target], entries[i]);
        _Save(entries);
    }

    public void Remove(string id)
    {
        var entries = List().ToList();
        entries.RemoveAt(_Index(entries, id));
        var folder = Path.Combine(Root, id);
        _Check(folder);
        var trash = Directory.CreateDirectory(Path.Combine(Root, REMOVED));
        _Check(trash.FullName);
        _Save(entries);
        Directory.Move(folder, Path.Combine(trash.FullName, id + DOT + Path.GetRandomFileName()));
    }

    private void _Save(List<ModEntry> entries)
    {
        var temp = Path.Combine(Root, STAGING + Path.GetRandomFileName());
        try
        {
            using (var writer = new StreamWriter(new FileStream(temp, FileMode.CreateNew, FileAccess.Write)))
                entries.ForEach(entry => writer.WriteLine((entry.Enabled ? ON : OFF) + entry.Id));

            if (new FileInfo(temp).Length > MAX_STATE) throw new InvalidDataException(LIMIT);

            File.Move(temp, OrderFile, true);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }
}
