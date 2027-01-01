using static BitHelper;
using Boom.Ctr.Gpu;
using Boom.Formats;
using Boom.Formats.Ctr;

namespace Boom.Ctr;

public sealed class Fs() : Service(PORT)
{
    private const string PORT = "fs:USER";
    private const int ENABLED = 1;
    private const int EMPTY = 0;
    private const int PATH_TYPE = 3;
    private const int SIZE_INDEX = 4;
    private const char TERMINATOR = '\0';
    private const int INITIALIZE = 0x0801;
    private const int INITIALIZE_SDK = 0x0861;
    private const int SET_PRIORITY = 0x0862;
    private const int GET_PRIORITY = 0x0863;
    private const int SD_DETECTED = 0x0817;
    private const int SD_WRITABLE = 0x0818;
    private const int OPEN_ARCHIVE = 0x080C;
    private const int SAVE_ARCHIVE = 0x4;
    private const string ARCHIVE_TRACE = "[fs] OpenArchive 0x4: save data not formatted";
    private const uint NOT_FORMATTED = 0xC8A04554;
    private const string ARCHIVE_ERROR = "[fs] OpenArchive 0x{0:X}";
    private const int HIGH_SHIFT = 32;
    private const int CLOSE_ARCHIVE = 0x080E;
    private const int OPEN_FILE = 0x0802;
    private const int HANDLE_INDEX = 2;
    private const int LENGTH_INDEX = 5;
    private const int OPEN_DIRECT = 0x0803;
    private const int CREATE_FILE = 0x0808;
    private const int CREATE_FLAGS = 0x6;
    private const uint ALREADY_EXISTS = 0xC82044BE;
    private const string CREATE_TRACE = "[fs] create \"{0}\" size 0x{1:X}";
    private const int DELETE_FILE = 0x0804;
    private const int CREATE_DIRECTORY = 0x0809;
    private const int CREATE_DIRECTORY_ALT = 0x080A;
    private const int DELETE_DIRECTORY = 0x0806;
    private const int DELETE_TREE = 0x0807;
    private const int OPEN_DIRECTORY = 0x080B;
    private const int GET_FORMAT = 0x0845;
    private const int FORMAT = 0x084C;
    private const int FORMAT_ALT = 0x0856;
    private const string FORMAT_MARKER = "formatted";
    private const string FORMAT_TRACE = "[fs] FormatSaveData";
    private const int PRIORITY = 0x0849;
    private const char PATH_SEPARATOR = '/';
    private const string PARENT_DIRECTORY = "..";
    private const string FORMAT_PATH = "save.formatted";
    private const int ROM_ARCHIVE = 0x3;
    private const string NOT_FOUND = "not found";
    private const string SUCCESS = "ok";
    private const string OPEN_TRACE = "[fs] open archive 0x{0:X} \"{1}\" flags {2} -> {3}";
    private const uint FILE_NOT_FOUND = 0xC8804478;
    public static readonly Fs INSTANCE = new();
    private Stream? _romfs;
    private readonly Dictionary<ulong, uint> _archives = new();
    private ulong _nextArchive = ENABLED;

    private Stream _RomFs()
    {
        if (_romfs is not null) return _romfs;

        if (Hle.CciPath is null) throw new InvalidOperationException("--cci <path> is required for RomFS.");

        var card = new Ncsd(Hle.CciPath);
        var partition = card.OpenPartition(EMPTY);
        const string crystal = "sc", fire = "fi";
        var replacements = partition.ProgramId switch
        {
            Guest.CRYSTAL_ID or Guest.CRYSTAL_EU_ID => ModLibrary.Active(crystal),
            Guest.FIRE_ID or Guest.FIRE_EU_ID => ModLibrary.Active(fire),
            _ => null
        };
        var rom = partition.OpenRomFs(replacements);
        if (!OperatingSystem.IsAndroid() && !OperatingSystem.IsIOS()) DspMixer.Banks = AudioBanks.Load(rom);
        _romfs = rom.Level3;
        CrystalObserver.Current?.Index(rom.Files, _romfs);
        FireObserver.Current?.Index(rom.Files, _romfs);
        return _romfs;
    }

    private static string _Path16(uint type, uint ptr, uint size) => type switch
    {
        PATH_TYPE => M.ReadCString(ptr, (int)size),
        SIZE_INDEX => System.Text.Encoding.Unicode.GetString(M.Span(ptr, (int)size)).TrimEnd(TERMINATOR),
        _ => string.Empty,
    };

    private void _OpenArchive(IpcRequest r)
    {
        if (r[IpcRequest.PARAM_1] == SAVE_ARCHIVE && !File.Exists(FormattedMarker))
        {
            Runtime.Log(ARCHIVE_TRACE);
            r.Reply(NOT_FORMATTED);
            return;
        }

        var h = _nextArchive++;
        lock (_archives) _archives[h] = r[IpcRequest.PARAM_1];
        Runtime.Log(string.Format(ARCHIVE_ERROR, r[IpcRequest.PARAM_1]));
        r.Ok((uint)h, (uint)ShiftRight(h, HIGH_SHIFT));
    }

    public override void Handle(IpcRequest r)
    {
        switch (r.Command)
        {
            case INITIALIZE or INITIALIZE_SDK or SET_PRIORITY: r.Ok(); break;
            case GET_PRIORITY: r.Ok(EMPTY); break;
            case SD_DETECTED: r.Ok(EMPTY); break;
            case SD_WRITABLE: r.Ok(EMPTY); break;
            case OPEN_ARCHIVE: _OpenArchive(r); break;
            case CLOSE_ARCHIVE: r.Ok(); break;
            case OPEN_FILE:
                {
                    var archive = _archives.GetValueOrDefault(Combine(ShiftLeft((ulong)r[IpcRequest.PARAM_3], HIGH_SHIFT), r[IpcRequest.PARAM_2]));
                    var path = _Path16(r[IpcRequest.PARAM_4], r[IpcRequest.PARAM_9], r[IpcRequest.PARAM_5]);
                    _Open(r, archive, path, r[IpcRequest.PARAM_6]);
                    break;
                }
            case OPEN_DIRECT:
                {
                    var path = _Path16(r[IpcRequest.PARAM_5], r[IpcRequest.PARAM_12], r[IpcRequest.PARAM_6]);
                    _Open(r, r[IpcRequest.PARAM_2], path, r[IpcRequest.PARAM_7]);
                    break;
                }
            case CREATE_FILE:
                {
                    var archive = _archives.GetValueOrDefault(Combine(ShiftLeft((ulong)r[IpcRequest.PARAM_3], HIGH_SHIFT), r[IpcRequest.PARAM_2]));
                    var path = _Path16(r[IpcRequest.PARAM_4], r[IpcRequest.PARAM_10], r[IpcRequest.PARAM_5]);
                    if (archive is SAVE_ARCHIVE or CREATE_FLAGS)
                    {
                        var host = _SaveFile(path);
                        if (File.Exists(host)) { r.Reply(ALREADY_EXISTS); break; }

                        using (var f = new FileStream(host, FileMode.CreateNew)) f.SetLength(Combine(ShiftLeft((long)r[IpcRequest.PARAM_8], HIGH_SHIFT), r[IpcRequest.PARAM_7]));
                        Runtime.Log(string.Format(CREATE_TRACE, path, r[IpcRequest.PARAM_7]));
                    }

                    r.Ok();
                    break;
                }
            case DELETE_FILE:
                {
                    var archive = _archives.GetValueOrDefault(Combine(ShiftLeft((ulong)r[IpcRequest.PARAM_3], HIGH_SHIFT), r[IpcRequest.PARAM_2]));
                    var path = _Path16(r[IpcRequest.PARAM_4], r[IpcRequest.PARAM_7], r[IpcRequest.PARAM_5]);
                    if (archive is SAVE_ARCHIVE or CREATE_FLAGS && File.Exists(_SaveFile(path))) File.Delete(_SaveFile(path));
                    r.Ok();
                    break;
                }
            case CREATE_DIRECTORY or CREATE_DIRECTORY_ALT or DELETE_DIRECTORY or DELETE_TREE: r.Ok(); break;
            case OPEN_DIRECTORY: r.Reply(EMPTY, null, [Kernel.Add(new KSession(new FsDirectory()))]); break;
            case GET_FORMAT: r.Ok(EMPTY, EMPTY, EMPTY, EMPTY); break;
            case FORMAT or FORMAT_ALT:
                {
                    Directory.CreateDirectory(Hle.SaveDir);
                    Array.ForEach(Directory.GetFiles(Hle.SaveDir), File.Delete);
                    File.WriteAllText(FormattedMarker, FORMAT_MARKER);
                    Runtime.Log(FORMAT_TRACE);
                    r.Ok();
                    break;
                }
            case PRIORITY: r.Ok(ENABLED, EMPTY); break;
            default: Unknown(r); break;
        }
    }

    private static string _SaveFile(string path)
    {
        Directory.CreateDirectory(Hle.SaveDir);
        return Path.Combine(Hle.SaveDir, path.TrimStart(PATH_SEPARATOR).Replace(PATH_SEPARATOR, Path.DirectorySeparatorChar));
    }

    private static string FormattedMarker => Path.Combine(Hle.SaveDir, PARENT_DIRECTORY, FORMAT_PATH);

    private void _Open(IpcRequest r, uint archive, string path, uint flags)
    {
        Stream? stream = null;
        if (archive == ROM_ARCHIVE) stream = new SubStream(_RomFs(), EMPTY, _RomFs().Length);
        else if (archive is SAVE_ARCHIVE or CREATE_FLAGS)
        {
            Directory.CreateDirectory(Hle.SaveDir);
            var host = Path.Combine(Hle.SaveDir, path.TrimStart(PATH_SEPARATOR).Replace(PATH_SEPARATOR, Path.DirectorySeparatorChar));
            if (File.Exists(host) || HasAny(flags, SIZE_INDEX))
                stream = new FileStream(host, HasAny(flags, SIZE_INDEX) ? FileMode.OpenOrCreate : FileMode.Open, HasAny(flags, HANDLE_INDEX) ? FileAccess.ReadWrite : FileAccess.Read);
        }

        Runtime.Log(string.Format(OPEN_TRACE, archive, path, flags, (stream is null ? NOT_FOUND : SUCCESS)));
        if (stream is null) { r.Reply(FILE_NOT_FOUND); return; }

        r.Reply(EMPTY, null, [Kernel.Add(new KSession(new FsFile(stream)))]);
    }
}

public sealed class FsFile(Stream stream) : Service(PORT)
{
    private const string PORT = "fs file";
    private const int READ = 0x0802;
    private const int HIGH_SHIFT = 32;
    private const int LENGTH_INDEX = 3;
    private const int WRITE = 0x0803;
    private const int GET_SIZE = 0x0804;
    private const int SET_SIZE = 0x0805;
    private const int CLOSE = 0x0808;
    private const int FLUSH = 0x0809;
    private bool _written;

    private void _Close()
    {
        if (stream is not FileStream file) return;

        file.Dispose();
        if (!_written) return;

        Launcher.HandheldEvents.Closed(file.Name);
    }

    public override void Handle(IpcRequest r)
    {
        switch (r.Command)
        {
            case READ:
                {
                    var offset = Combine(ShiftLeft((long)r[IpcRequest.PARAM_2], HIGH_SHIFT), r[IpcRequest.PARAM_1]);
                    var size = (int)r[IpcRequest.PARAM_3];
                    var dst = r[IpcRequest.PARAM_5];
                    int read;
                    lock (stream)
                    {
                        stream.Position = Math.Min(offset, stream.Length);
                        read = stream.Read(M.Span(dst, size));
                    }

                    if (stream is SubStream)
                    {
                        CrystalObserver.Current?.Read(offset, read);
                        FireObserver.Current?.Read(offset, read);
                    }

                    r.Ok((uint)read);
                    break;
                }
            case WRITE:
                {
                    var offset = Combine(ShiftLeft((long)r[IpcRequest.PARAM_2], HIGH_SHIFT), r[IpcRequest.PARAM_1]);
                    var size = (int)r[IpcRequest.PARAM_3];
                    lock (stream)
                    {
                        stream.Position = offset;
                        stream.Write(M.Span(r[IpcRequest.PARAM_6], size));
                        _written = true;
                    }

                    r.Ok((uint)size);
                    break;
                }
            case GET_SIZE: { var len = stream.Length; r.Ok((uint)len, (uint)ShiftRight(len, HIGH_SHIFT)); break; }
            case SET_SIZE: stream.SetLength(Combine(ShiftLeft((long)r[IpcRequest.PARAM_2], HIGH_SHIFT), r[IpcRequest.PARAM_1])); r.Ok(); break;
            case CLOSE: _Close(); r.Ok(); break;
            case FLUSH: stream.Flush(); r.Ok(); break;
            default: Unknown(r); break;
        }
    }
}

public sealed class FsDirectory() : Service(PORT)
{
    private const string PORT = "fs directory";
    private const int READ = 0x0801;
    private const int EMPTY = 0;
    private const int CLOSE = 0x0802;
    public override void Handle(IpcRequest r)
    {
        switch (r.Command)
        {
            case READ: r.Ok(EMPTY); break;
            case CLOSE: r.Ok(); break;
            default: Unknown(r); break;
        }
    }
}
