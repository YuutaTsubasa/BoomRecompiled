using System.Collections.Concurrent;
using Boom.Formats;
using Boom.Formats.Wiiu;

namespace Boom.Wiiu;

internal static partial class Fs
{
    private sealed class OpenDir
    {
        public required List<(string Name, bool IsDir, long Size)> Entries;
        public int Next;
    }

    private const int FIRST_HANDLE = 0x100, VOLUME_PREFIX = 4, SAVE_LENGTH = 9;
    private const int VOLUME_READY = 1, INVALID_HANDLE = 0, BINK_HEADER = 44, BOOT_FRAMES = 3;
    private const int FRAME_COUNT = 8, DUPLICATE_COUNT = 16, BAD_HANDLE = 17, EMPTY_COUNT = 0;
    private const int ASYNC_OFFSET = 8, STAT_SIZE = 0x64, FLAGS = 0x00, READ_WRITE = 0x666;
    private const int PERMISSIONS = 0x04, SIZE = 0x10, ALLOCATED = 0x14, DIRECTORY_SIZE = 0;
    private const int CALLBACK_CONTEXT = 4, CALLBACK_QUEUE = 8;
    private const string SAVE_DIRECTORY = "save", META = "/vol/meta", CODE = "/vol/code";
    private const string CONTENT = "/vol/content", SAVE_VOLUME = "/vol/save", SEPARATOR = "/";
    private const string REPEATED = "//", BOOT_LOGO = "/sonic_boom_boot_logos.bk2";
    private const string MOVIE_LOG = "[menu] shortened boot movie";
    private const char SLASH = '/', BACKSLASH = '\\', UPDATE = '+', APPEND = 'a', WRITE = 'w';
    private const uint FILE = 0x01000000u, DIRECTORY = 0x80000000u;

    private const int STATUS_OK = 0, STATUS_END = -2, STATUS_NOT_FOUND = -6, STATUS_EXISTS = -5;
    private const string DISC_LOG = "[fs] disc ready: {0} files";
    private const string CWD_LOG = "[fs] cwd {0}";
    private const string VOLUME_ERROR = "[fs] open {0}: unknown volume";
    private const string OPEN_LOG = "[fs] open {0} -> {1}";
    private const string DIRECTORY_LOG = "[fs] opendir {0} -> {1} entries";
    private const string CALLBACK_LOG = "[fs] async callback 0x{0:X8} status {1}";
    private const string MISSING_IMAGE = "Choose a Wii U game source.";
    private const string LYRIC = "rol", MOD_LOG = "[mods] replaced ", SKIP_LOG = "[mods] skipped materials: ";
    private static readonly ReaderWriterLockSlim CONTENT_LOCK = new();
    private static volatile WiiUContent? _content;
    private static Dictionary<string, FstFile> _files = new(StringComparer.OrdinalIgnoreCase);
    private static HashSet<string> _dirs = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<uint, OpenFile> FILES = new();
    private static readonly ConcurrentDictionary<uint, OpenDir> DIRS = new();
    private static int _nextHandle = FIRST_HANDLE;
    private static readonly LanSave? SESSION = LanSession.Requested ? new() : null;
    public static string SaveRoot => SESSION?.Root ?? SAVE_DIRECTORY;
    internal static bool FirstLoadMod => _content is ModContent { ReplacesFirstLoad: true };

    private static void _EnsureDisc()
    {
        if (_content != null) return;

        CONTENT_LOCK.EnterWriteLock();
        try
        {
            if (_content != null) return;

            if (Threads.HasExited) throw new GuestExitException(Threads.ExitCode);

            var options = Runtime.Options;
            var path = options.WuxPath ?? throw new GuestException(MISSING_IMAGE);
            var content = WiiUContent.Open(path, options.DiscKeyPath, options.CommonKeyPath);
            try
            {
                var mods = SESSION != null ? null : Environment.GetEnvironmentVariable(ModLibrary.SETTING);
                var library = string.IsNullOrEmpty(mods) ? null : new ModLibrary(mods, LYRIC);
                content = ModContent.Mount(content, library, name => Log.Write(MOD_LOG + name),
                    name => Log.Write(SKIP_LOG + name), SESSION == null && GameLaunch.Arguments.Contains(ModContent.LUMINOUS_STYLE));

                if (SESSION == null) _OpenAddOnContent(path, content);
                _Mount(content);
            }
            catch
            {
                _addOn?.Dispose();
                _addOn = null;
                content.Dispose();
                throw;
            }
        }
        finally { CONTENT_LOCK.ExitWriteLock(); }
    }

    private static void _Mount(WiiUContent content)
    {
        var files = new Dictionary<string, FstFile>(content.Files.Count, StringComparer.OrdinalIgnoreCase);
        content.Files.ToList().ForEach(file => files[file.Path] = file);
        _addOn?.Files.ToList().ForEach(file => files.Add(file.Path, file));
        var dirs = files.Keys.SelectMany(path => Enumerable.Range(0, path.Length)
            .Where(i => i > 0 && path[i] == SLASH).Select(i => path[..i]))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (Runtime.Image != null) Directory.CreateDirectory(SaveRoot);

        Log.Write(string.Format(DISC_LOG, files.Count));
        _files = files;
        _dirs = dirs;
        _content = content;
    }

    internal static void CloseContent()
    {
        CONTENT_LOCK.EnterWriteLock();
        try
        {
            var content = _content;
            _content = null;
            _addOn?.Dispose();
            _addOn = null;
            content?.Dispose();
            SESSION?.Dispose();
        }
        finally { CONTENT_LOCK.ExitWriteLock(); }
    }

    private static readonly string[] DISC_VOLUMES = [CONTENT, CODE, META, LyricAddOn.MOUNT];
    private static readonly byte[] BINK_MAGIC = "KB2"u8.ToArray();

    private static string? _DiscPath(string path)
    {
        if (!DISC_VOLUMES.Any(prefix => path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))) return null;

        return path[VOLUME_PREFIX..].TrimEnd(SLASH);
    }

    private static string? _HostPath(string path)
    {
        if (!path.StartsWith(SAVE_VOLUME, StringComparison.OrdinalIgnoreCase)) return null;

        var relative = path[SAVE_LENGTH..].TrimStart(SLASH).Replace(SLASH, Path.DirectorySeparatorChar);
        return SESSION == null ? Path.Combine(SaveRoot, relative) : SESSION.Resolve(relative);
    }

    private static string _cwd = CONTENT;

    private const string SLASH_RUN = "/+";

    private static string _Normalize(string path)
    {
        path = path.Replace(BACKSLASH, SLASH);
        if (!path.StartsWith(SLASH)) path = _cwd.TrimEnd(SLASH) + SEPARATOR + path;
        if (path.Contains(REPEATED)) return System.Text.RegularExpressions.Regex.Replace(path, SLASH_RUN, SEPARATOR);

        return path;
    }

    [Export("coreinit", "FSAddClient")]
    [Export("coreinit", "FSDelClient")]
    [Export("coreinit", "FSInitCmdBlock")]
    [Export("coreinit", "FSSetStateChangeNotification")]
    [Export("coreinit", "FSGetLastError")]
    [Export("coreinit", "FSGetErrorCodeForViewer")]
    [Export("coreinit", "FSInit")]
    [Export("coreinit", "FSShutdown")]
    public static void Ok(Cpu c) => c.r3 = STATUS_OK;

    [Export("coreinit", "FSChangeDir")]
    public static void ChangeDir(Cpu c)
    {
        _cwd = _Normalize(M.ReadCString(c.r5)).TrimEnd(SLASH);
        Log.Write(string.Format(CWD_LOG, _cwd));
        c.r3 = STATUS_OK;
    }

    [Export("coreinit", "FSGetVolumeState")]
    public static void VolumeState(Cpu c) => c.r3 = VOLUME_READY;

    private static int _Open(string path, string mode, out uint handle)
    {
        _EnsureDisc();
        handle = INVALID_HANDLE;
        path = _Normalize(path);
        Display.MenuFileOpened(path);
        var disc = _DiscPath(path);
        if (disc is not null)
        {
            if (!_files.TryGetValue(disc, out var f)) return STATUS_NOT_FOUND;

            Runtime.Occlusion?.Opened(disc);
            Runtime.Split?.Opened(disc);
            var portraits = Runtime.Coop?.Opened(disc);
            Runtime.Actions?.Opened(disc);
            Launcher.LyricEvents.Route?.Opened(disc, Launcher.LyricEvents.Earn);
            handle = (uint)Interlocked.Increment(ref _nextHandle);
            FILES[handle] = new OpenFile { Disc = _ResolveFile(f), Portraits = portraits };
            return STATUS_OK;
        }

        var host = _HostPath(path);
        if (host is null) { Log.Write(string.Format(VOLUME_ERROR, path)); return STATUS_NOT_FOUND; }

        var write = mode.Contains(WRITE) || mode.Contains(APPEND) || mode.Contains(UPDATE);
        if (!write && !File.Exists(host)) return STATUS_NOT_FOUND;

        Directory.CreateDirectory(Path.GetDirectoryName(host)!);
        var fm = mode.FirstOrDefault() switch
        {
            WRITE => FileMode.Create,
            APPEND => FileMode.Append,
            _ => FileMode.Open
        };
        handle = (uint)Interlocked.Increment(ref _nextHandle);
        FILES[handle] = new OpenFile { Host = new FileStream(host, fm, write ? FileAccess.ReadWrite : FileAccess.Read, FileShare.ReadWrite) };
        return STATUS_OK;
    }

    [Export("coreinit", "FSOpenFile")]
    public static void FsOpenFile(Cpu c)
    {
        var path = M.ReadCString(c.r5);
        var status = _Open(path, M.ReadCString(c.r6), out var handle);
        if (status == STATUS_OK)
        {
            M.W32(c.r7, handle);
            Display.STORY?.Opened(path);
        }

        const string handlePrefix = "#";
        var result = status == 0 ? handlePrefix + handle : status.ToString();
        Log.Write(string.Format(OPEN_LOG, path, result));
        c.r3 = (uint)status;
    }

    [Export("coreinit", "FSOpenFileAsync")]
    public static void FsOpenFileAsync(Cpu c)
    {
        var async = c.r9;
        var client = c.r3; var block = c.r4;
        FsOpenFile(c);
        _Complete(c, async, client, block);
    }

    [Export("coreinit", "FSCloseFile")]
    public static void FsCloseFile(Cpu c)
    {
        if (FILES.TryRemove(c.r5, out var f)) f.Dispose();
        c.r3 = STATUS_OK;
    }

    [Export("coreinit", "FSCloseFileAsync")]
    public static void FsCloseFileAsync(Cpu c)
    {
        var async = c.r7;
        var client = c.r3; var block = c.r4;
        FsCloseFile(c);
        _Complete(c, async, client, block);
    }

    private static int _Read(OpenFile f, uint buffer, uint bytes, long position)
    {
        var span = M.Span(buffer, (int)bytes);
        if (f.Disc is { } d)
        {
            var n = _ReadContent(d, position, span);
            if (f.Portraits?.Read(position, span[..n]) == true) f.Portraits = null;
            if (MenuStartup.Waiting && position == 0 && n >= BINK_HEADER &&
                d.Path.EndsWith(BOOT_LOGO, StringComparison.OrdinalIgnoreCase) &&
                span.StartsWith(BINK_MAGIC))
            {

                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(span[FRAME_COUNT..], BOOT_FRAMES);
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(span[DUPLICATE_COUNT..], BOOT_FRAMES);
                Log.Write(MOVIE_LOG);
            }

            return n;
        }

        f.Host!.Position = position;
        return f.Host.Read(span);
    }

    [Export("coreinit", "FSReadFile")]
    public static void FsReadFile(Cpu c)
    {

        if (!FILES.TryGetValue(c.r8, out var f)) { c.r3 = unchecked((uint)-BAD_HANDLE); return; }

        var n = _Read(f, c.r5, c.r6 * c.r7, f.Position);
        f.Position += n;
        c.r3 = c.r6 == 0 ? EMPTY_COUNT : (uint)(n / c.r6);
    }

    [Export("coreinit", "FSReadFileAsync")]
    public static void FsReadFileAsync(Cpu c)
    {
        var async = M.R32(c.r1 + ASYNC_OFFSET);
        var client = c.r3; var block = c.r4;
        FsReadFile(c);
        _Complete(c, async, client, block);
    }

    [Export("coreinit", "FSReadFileWithPos")]
    public static void FsReadFileWithPos(Cpu c)
    {

        if (!FILES.TryGetValue(c.r9, out var f)) { c.r3 = unchecked((uint)-BAD_HANDLE); return; }

        var n = _Read(f, c.r5, c.r6 * c.r7, c.r8);
        f.Position = c.r8 + n;
        c.r3 = c.r6 == 0 ? EMPTY_COUNT : (uint)(n / c.r6);
    }

    [Export("coreinit", "FSWriteFile")]
    public static void FsWriteFile(Cpu c)
    {
        if (!FILES.TryGetValue(c.r8, out var f) || f.Host is null) { c.r3 = unchecked((uint)-BAD_HANDLE); return; }

        f.Host.Position = f.Position;
        f.Host.Write(M.Span(c.r5, (int)(c.r6 * c.r7)));
        f.Written = true;
        f.Position += c.r6 * c.r7;
        c.r3 = c.r7;
    }

    [Export("coreinit", "FSWriteFileAsync")]
    public static void FsWriteFileAsync(Cpu c)
    {
        var async = M.R32(c.r1 + ASYNC_OFFSET);
        var client = c.r3; var block = c.r4;
        FsWriteFile(c);
        _Complete(c, async, client, block);
    }

    [Export("coreinit", "FSSetPosFile")]
    public static void FsSetPos(Cpu c)
    {
        if (FILES.TryGetValue(c.r5, out var f)) f.Position = c.r6;
        c.r3 = STATUS_OK;
    }

    [Export("coreinit", "FSGetPosFile")]
    public static void FsGetPos(Cpu c)
    {
        if (FILES.TryGetValue(c.r5, out var f)) M.W32(c.r6, (uint)f.Position);
        c.r3 = STATUS_OK;
    }

    private static void _WriteStat(uint stat, bool dir, long size)
    {
        M.Span(stat, STAT_SIZE).Clear();
        M.W32(stat + FLAGS, dir ? DIRECTORY : FILE);
        M.W32(stat + PERMISSIONS, READ_WRITE);
        M.W32(stat + SIZE, (uint)size);
        M.W32(stat + ALLOCATED, (uint)size);
    }

    [Export("coreinit", "FSGetStatFile")]
    public static void FsGetStatFile(Cpu c)
    {
        if (!FILES.TryGetValue(c.r5, out var f)) { c.r3 = unchecked((uint)-BAD_HANDLE); return; }

        _WriteStat(c.r6, false, f.Size);
        c.r3 = STATUS_OK;
    }

    [Export("coreinit", "FSGetStatFileAsync")]
    public static void FsGetStatFileAsync(Cpu c)
    {
        var async = c.r8;
        var client = c.r3; var block = c.r4;
        FsGetStatFile(c);
        _Complete(c, async, client, block);
    }

    [Export("coreinit", "FSGetStat")]
    public static void FsGetStat(Cpu c)
    {
        _EnsureDisc();
        var path = _Normalize(M.ReadCString(c.r5));
        var disc = _DiscPath(path);
        if (disc is not null)
        {
            if (_files.TryGetValue(disc, out var f)) { _WriteStat(c.r6, false, _ResolveFile(f).Size); c.r3 = STATUS_OK; return; }

            if (_dirs.Contains(disc) || disc.Length == 0) { _WriteStat(c.r6, true, DIRECTORY_SIZE); c.r3 = STATUS_OK; return; }

            c.r3 = unchecked((uint)STATUS_NOT_FOUND);
            return;
        }

        var host = _HostPath(path);
        if (host is not null && File.Exists(host)) { _WriteStat(c.r6, false, new FileInfo(host).Length); c.r3 = STATUS_OK; return; }

        if (host is not null && Directory.Exists(host)) { _WriteStat(c.r6, true, DIRECTORY_SIZE); c.r3 = STATUS_OK; return; }

        c.r3 = unchecked((uint)STATUS_NOT_FOUND);
    }

    [Export("coreinit", "FSRemove")]
    public static void FsRemove(Cpu c)
    {
        var host = _HostPath(_Normalize(M.ReadCString(c.r5)));
        if (host is not null && File.Exists(host)) { File.Delete(host); c.r3 = STATUS_OK; return; }

        c.r3 = unchecked((uint)STATUS_NOT_FOUND);
    }
}
