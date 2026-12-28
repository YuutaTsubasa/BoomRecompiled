using Boom.Formats.Wiiu;

namespace Boom.Wiiu;

internal static partial class Fs
{
    private static FstFile _ResolveFile(FstFile file)
    {
        if (_content is not ModContent) return file;

        CONTENT_LOCK.EnterReadLock();
        try { return _content?.Resolve(file) ?? throw new GuestExitException(Threads.ExitCode); }
        finally { CONTENT_LOCK.ExitReadLock(); }
    }

    private static IEnumerable<(string Name, bool Directory, long Size)> _DiscEntries(string disc)
    {
        var prefix = disc + SEPARATOR;
        return _files.Values.Where(f => f.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).Select(f =>
        {
            var rest = f.Path[prefix.Length..];
            var slash = rest.IndexOf(SLASH);
            var name = slash < 0 ? rest : rest[..slash];
            return (name, slash >= 0, slash < 0 ? _ResolveFile(f).Size : DIRECTORY_SIZE);
        }).DistinctBy(entry => entry.name, StringComparer.OrdinalIgnoreCase);
    }

    [Export("coreinit", "FSOpenDir")]
    public static void FsOpenDir(Cpu c)
    {
        _EnsureDisc();
        var path = _Normalize(M.ReadCString(c.r5)).TrimEnd(SLASH);
        var entries = new List<(string, bool, long)>();
        var disc = _DiscPath(path);
        if (disc is not null)
        {
            if (!_dirs.Contains(disc) && disc.Length > 0) { c.r3 = unchecked((uint)STATUS_NOT_FOUND); return; }

            entries.AddRange(_DiscEntries(disc));
        }
        else
        {
            var host = _HostPath(path);
            if (host is null || !Directory.Exists(host)) { c.r3 = unchecked((uint)STATUS_NOT_FOUND); return; }

            entries.AddRange(Directory.GetDirectories(host).Select(d => (Path.GetFileName(d), true, (long)DIRECTORY_SIZE)));
            entries.AddRange(Directory.GetFiles(host).Select(f => (Path.GetFileName(f), false, new FileInfo(f).Length)));
        }

        var handle = (uint)Interlocked.Increment(ref _nextHandle);
        DIRS[handle] = new OpenDir { Entries = entries };
        M.W32(c.r6, handle);
        Log.Write(string.Format(DIRECTORY_LOG, path, entries.Count));
        c.r3 = STATUS_OK;
    }

    [Export("coreinit", "FSReadDir")]
    public static void FsReadDir(Cpu c)
    {
        if (!DIRS.TryGetValue(c.r5, out var d) || d.Next >= d.Entries.Count) { c.r3 = unchecked((uint)STATUS_END); return; }

        var (name, isDir, size) = d.Entries[d.Next++];
        _WriteStat(c.r6, isDir, size);
        M.WriteCString(c.r6 + STAT_SIZE, name);
        c.r3 = STATUS_OK;
    }

    [Export("coreinit", "FSCloseDir")]
    public static void FsCloseDir(Cpu c)
    {
        DIRS.TryRemove(c.r5, out _);
        c.r3 = STATUS_OK;
    }

    private static void _Complete(Cpu c, uint asyncParams, uint client, uint block)
    {
        var status = c.r3;
        if (asyncParams == 0) return;

        var callback = M.R32(asyncParams);
        var context = M.R32(asyncParams + CALLBACK_CONTEXT);
        var queue = M.R32(asyncParams + CALLBACK_QUEUE);
        if (callback != 0)
        {
            Log.Write(string.Format(CALLBACK_LOG, callback, (int)status));
            Guest.Call(c, callback, client, block, status, context);
        }
        else if (queue != 0)
        {
            throw new GuestException("FS async completion through a message queue is not implemented yet", c);
        }

        c.r3 = STATUS_OK;
    }
}
