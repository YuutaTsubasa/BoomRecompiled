namespace Boom.Formats.Wiiu;

internal sealed class FolderFiles(string root) : IDisposable
{
    private const int MAX_HANDLES = 32, MAX_FILES = 200000, MAX_DEPTH = 64;
    private const int START = 0, NO_FLAGS = 0, EOF = 0, UNBUFFERED = 0;
    private const char BACKSLASH = '\\', COLON = ':';
    private const string SLASH = "/";
    private const string UNSAFE = "Choose a local game folder without links or duplicate paths.";
    private readonly List<string> _paths = [];
    private readonly Dictionary<int, FileStream> _open = [];
    private readonly Queue<int> _order = new();
    private bool _disposed;

    internal bool HasDirectory(string name) => Directory.Exists(Path.Combine(root, name));

    internal IEnumerable<FstFile> List(string subfolder, string[] volumes)
    {
        _Check(root);
        var dir = Path.Combine(root, subfolder);
        if (!Directory.Exists(dir)) return [];

        _Check(dir);
        return volumes.SelectMany(volume =>
        {
            var path = Path.Combine(dir, volume);
            return Directory.Exists(path) ? _Enumerate(path, SLASH + volume, MAX_DEPTH) : [];
        });
    }

    private static void _Check(string path)
    {
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException(UNSAFE);
    }

    private IEnumerable<FstFile> _Enumerate(string dir, string prefix, int depth)
    {
        if (depth <= 0) throw new InvalidDataException(UNSAFE);

        _Check(dir);
        return new DirectoryInfo(dir).EnumerateFileSystemInfos().SelectMany(item =>
        {
            if (item.Attributes.HasFlag(FileAttributes.ReparsePoint) || item.Name.AsSpan().ContainsAny(BACKSLASH, COLON))
                throw new InvalidDataException(UNSAFE);

            var name = prefix + SLASH + item.Name;
            if (item is not FileInfo file) return _Enumerate(item.FullName, name, depth - 1);

            return new[] { Add(name, file) };
        });
    }

    internal FstFile Add(string name, FileInfo file)
    {
        if (_paths.Count >= MAX_FILES) throw new InvalidDataException("Too many Wii U files.");

        var index = _paths.Count;
        _paths.Add(file.FullName);
        return new FstFile(name, START, file.Length, index, NO_FLAGS);
    }

    private void _CheckParents(string path)
    {
        _Check(path);
        if (path.Equals(root, StringComparison.Ordinal)) return;

        _CheckParents(Path.GetDirectoryName(path) ?? throw new InvalidDataException(UNSAFE));
    }

    private FileStream _Open(int index)
    {
        if (_open.TryGetValue(index, out var stream)) return stream;

        var path = _paths[index];
        _CheckParents(path);
        if (_open.Count == MAX_HANDLES && _open.Remove(_order.Dequeue(), out var old)) old.Dispose();

        stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, UNBUFFERED, FileOptions.RandomAccess);
        _open.Add(index, stream);
        _order.Enqueue(index);
        return stream;
    }

    internal int ReadAt(FstFile file, long position, Span<byte> destination)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(position);
        lock (_open)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (position >= file.Size || destination.IsEmpty) return EOF;

            var stream = _Open(file.Section);
            var size = (int)Math.Min(destination.Length, file.Size - position);
            stream.Position = position;
            stream.ReadExactly(destination[..size]);
            return size;
        }
    }

    public void Dispose()
    {
        lock (_open)
        {
            _disposed = true;
            _open.Values.ToList().ForEach(stream => stream.Dispose());
            _open.Clear();
        }
    }
}
