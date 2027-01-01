#if IOS
using System.Security.Cryptography;

namespace Boom.Launcher;

internal static class IosImport
{
    private const string DOCUMENTS_FOLDER = "Boom", INBOX = "ROMs", IMPORTS = "rom-imports";
    private const string FIRST = "a", SECOND = "b", ACTIVE = "active", PENDING = "pending";
    private const string BINARY = "gen/bin/Release/net11.0", DLL = ".dll";
    private const string WUX = ".wux", WUA = ".wua", CCI = ".cci", CIA = ".cia", CARTRIDGE = ".3ds";
    private const string IMAGE = "image", DISC = ".disckey", COMMON = "wiiu-common.key";
    private const string COPYING = "Copying ROM. Keep Boom Recompiled open.";
    private const string COPY_PROGRESS = "Copying ROM {0:P0}. Keep Boom Recompiled open.";
    private const string MULTIPLE = "Leave just one ROM in this game's ROMs folder.";
    private const string KEYS = "Add a matching .disckey and wiiu-common.key beside the WUX. Both must be 16 bytes.";
    private const string INVALID = "Check the ROM and game. Use a complete local copy in Files.";
    private const string FAILED = "Import failed. Check the ROM, free space and available memory.";
    private const int KEY_BYTES = 16, SLOT_LENGTH = 1, DIGEST_LENGTH = 64, AMBIGUOUS_COUNT = 2;
    private const int CHUNK_SIZE = 1024 * 1024;
    private const long MAX_IMAGE = 12L * 1024 * 1024 * 1024;
    private static string _root = null!;
    private static Task? _job;
    private static volatile string _progress = COPYING;

    internal static void Initialize(string root)
    {
        _root = Path.Combine(root, IMPORTS);
        Array.ForEach(Game.All, game =>
        {
            try { _Inbox(game); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        });
    }

    private static DirectoryInfo? _Inbox(Game game)
    {
        var shared = new DirectoryInfo(Path.Combine(MobileHost.IosDocuments!, DOCUMENTS_FOLDER));
        var inbox = new DirectoryInfo(Path.Combine(shared.FullName, INBOX));
        var folder = new DirectoryInfo(Path.Combine(inbox.FullName, game.Id));
        if (shared.LinkTarget != null || inbox.LinkTarget != null || folder.LinkTarget != null) return null;

        return Directory.CreateDirectory(folder.FullName);
    }

    internal static bool TryBegin(Game game)
    {
        if (_job != null) return true;

        _progress = COPYING;
        try
        {
            var folder = _Inbox(game);
            if (folder == null) return false;

            var images = folder.EnumerateFiles().Where(file => _Supported(game, file.Extension))
                .Take(AMBIGUOUS_COUNT).ToArray();
            if (images.Length == 0) return false;

            _job = images.Length == AMBIGUOUS_COUNT
                ? Task.FromException(new InvalidDataException(MULTIPLE))
                : Task.Run(() => _Prepare(game, images.Single()));
        }
        catch (Exception error) { _job = Task.FromException(error); }

        return true;
    }

    private static bool _Supported(Game game, string extension) => extension.ToLowerInvariant() switch
    {
        WUX or WUA => game.WiiU,
        CCI or CARTRIDGE or CIA => !game.WiiU,
        _ => false
    };

    internal static bool Poll(out bool imported, out string? message)
    {
        imported = false;
        message = _progress;
        if (_job is not { IsCompleted: true } job) return false;

        _job = null;
        try
        {
            job.GetAwaiter().GetResult();
            imported = true;
            message = null;
        }
        catch (InvalidDataException error) { message = error.Message; }
        catch (Exception) { message = FAILED; }

        return true;
    }

    private static string _Directory(Game game) => Path.Combine(_root, game.Id);
    private static string _Assembly(string directory, Game game) => Path.Combine(directory, BINARY, game.Assembly + DLL);

    private static (string Slot, string Digest)? _Active(Game game)
    {
        var file = Path.Combine(_Directory(game), ACTIVE);
        if (!File.Exists(file)) return null;

        var marker = File.ReadAllText(file);
        if (marker.Length != SLOT_LENGTH + DIGEST_LENGTH || marker[..SLOT_LENGTH] is not (FIRST or SECOND) ||
            !marker[SLOT_LENGTH..].All(char.IsAsciiHexDigitUpper)) return null;

        return (marker[..SLOT_LENGTH], marker[SLOT_LENGTH..]);
    }

    internal static string GameDirectory(string documents, Game game) => _Active(game) is { } current
        ? Path.Combine(_Directory(game), current.Slot)
        : Path.Combine(documents, DOCUMENTS_FOLDER, game.Id);

    internal static string? Digest(Game game, string path)
    {
        if (_Active(game) is not { } current) return null;

        var expected = _Assembly(Path.Combine(_Directory(game), current.Slot), game);
        return path == expected ? current.Digest : null;
    }

    private static void _Prepare(Game game, FileInfo image)
    {
        var root = _Directory(game);
        var previous = _Active(game);
        var slot = previous?.Slot == FIRST ? SECOND : FIRST;
        var stage = Path.Combine(root, slot);
        if (Directory.Exists(stage)) Directory.Delete(stage, recursive: true);

        Directory.CreateDirectory(stage);
        try
        {
            _Stage(game, image, stage);
            MobilePreparation.Prepare(game.Id, stage, text => _progress = text, CancellationToken.None);
            string digest;
            using (var stream = File.OpenRead(_Assembly(stage, game)))
                digest = Convert.ToHexString(SHA256.HashData(stream));

            var pending = Path.Combine(root, PENDING);
            File.WriteAllText(pending, slot + digest);
            File.Move(pending, Path.Combine(root, ACTIVE), overwrite: true);
        }
        catch
        {
            _Discard(stage);
            throw;
        }

        if (previous is not { } old) return;

        _Discard(Path.Combine(root, old.Slot));
    }

    private static void _Discard(string directory)
    {
        try { Directory.Delete(directory, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static void _Stage(Game game, FileInfo image, string stage)
    {
        var extension = game.WiiU ? image.Extension.ToLowerInvariant() : CCI;
        if (extension == WUX)
        {
            _Copy(new FileInfo(Path.ChangeExtension(image.FullName, DISC)), Path.Combine(stage, IMAGE + DISC), key: true);
            _Copy(new FileInfo(Path.Combine(image.DirectoryName!, COMMON)), Path.Combine(stage, COMMON), key: true);
        }

        _Copy(image, Path.Combine(stage, IMAGE + extension), key: false);
    }

    private static void _Copy(FileInfo file, string destination, bool key)
    {
        var error = key ? KEYS : INVALID;
        if (!file.Exists || file.LinkTarget != null) throw new InvalidDataException(error);

        using var source = file.OpenRead();
        if (!source.CanSeek) throw new InvalidDataException(error);

        var size = source.Length;
        if (key ? size != KEY_BYTES : size is <= 0 or > MAX_IMAGE) throw new InvalidDataException(error);

        using var target = File.Open(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        var buffer = new byte[key ? KEY_BYTES : CHUNK_SIZE];
        EventPump.RunUntil(() =>
        {
            var count = (int)Math.Min(buffer.Length, size - source.Position);
            var bytes = buffer.AsSpan()[..count];
            source.ReadExactly(bytes);
            target.Write(bytes);
            if (!key) _progress = string.Format(COPY_PROGRESS, (double)source.Position / size);

            return source.Position == size;
        });
        if (source.Length != size) throw new InvalidDataException(error);
    }
}
#endif
