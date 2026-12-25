using System.Buffers.Binary;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Xml.Linq;

namespace Boom.Launcher;

internal static class IosTransfer
{
    private const string IMPORT = "ios-import", FOLDER = "Boom", TRUST = "ios-trust", PIN = ".sha256";
    private const string BIN = "gen/bin/Release/net11.0/", DLL = ".dll", TEMPORARY = ".tmp";
    private const string CARD = "image.cci", CODE = "code.bin", HEADER = "exheader.bin";
    private const string DISC = "image.wux", DISC_KEY = "image.disckey", COMMON_KEY = "wiiu-common.key";
    private const string RPX = "code/WiiULauncher.rpx";
    internal const string OUTPUT = "Boom-personal-unsigned.ipa";
    private const string PREVIEW_HASH = "87F44EB13F5D6F331C928BCFDB7E8E210E3392D8CEB9B38E20985E5FACB2B10B";
    private const string PREVIEW_METADATA = "BoomIosPreviewSha256";
    private const int MAX_IPA_BYTES = 128 * 1024 * 1024, PIN_MODE = unchecked((int)0x81A40000);
    private const string APP = "Payload/BoomRecompiled.app/", TRUST_FILE = APP + "BoomTrust.plist", INFO = APP + "Info.plist";
    private const char BACKSLASH = '\\', SEPARATOR = '/';
    private const string SIGNATURE = "_CodeSignature", PROFILE = ".mobileprovision", PARENT = "..";
    private const string ROOT = "plist", VERSION = "version", FORMAT = "1.0", DICT = "dict", KEY = "key", VALUE = "string";
    private const string WRONG_IPA = "Choose the original unsigned iOS preview IPA matching this launcher or v0.1.1.";
    private const string INVALID_GAME = "Specify each prepared game once using sc, fi or rol.";
    private const string INVALID_INPUT = "Incomplete iOS import.";
    private const string MOVE_OUTPUT = "Move the previous personalized IPA before creating another one.";
    private const string LOCAL_ONLY = "iOS game preparation is local only.";
    private static readonly string[] CI_VARIABLES = ["CI", "GITHUB_ACTIONS", "TF_BUILD", "JENKINS_URL"];

    internal static bool InCI => CI_VARIABLES.Any(name => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name)));

    private static void _LocalOnly()
    {
        if (InCI)
            throw new InvalidOperationException(LOCAL_ONLY);
    }

    private static Game _Game(string id) => Game.All.SingleOrDefault(game => game.Id == id)
        ?? throw new InvalidDataException(INVALID_GAME);

    private static string _Assembly(Game game) => BIN + game.Assembly + DLL;
    private static string _Import(string work, Game game) => Path.Combine(work, IMPORT, FOLDER, game.Id);
    private static string _Pin(string work, Game game) => Path.Combine(work, TRUST, game.Id + PIN);

    private static string _Digest(string file)
    {
        using var stream = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    internal static void Prepare(string work, string gameId, string[] paths)
    {
        _LocalOnly();
        var game = _Game(gameId);
        var assembly = _Assembly(game);
        string[] names = game.WiiU ? [DISC, DISC_KEY, COMMON_KEY, RPX, assembly] : [CARD, CODE, HEADER, assembly];
        if (paths.Length != names.Length || !paths.All(path => new FileInfo(path) is { Exists: true, Length: > 0 }))
            throw new InvalidDataException(INVALID_INPUT);

        var destination = _Import(work, game);
        var pin = _Pin(work, game);
        if (Path.Exists(destination) || Path.Exists(pin))
            throw new IOException($"Move the previous {game.Id} import folder and its {game.Id}.sha256 fingerprint first.");

        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        Directory.CreateDirectory(Path.GetDirectoryName(pin)!);
        var stage = Path.Combine(work, Guid.NewGuid() + TEMPORARY);
        Directory.CreateDirectory(stage);
        try
        {
            Array.ForEach(names.Zip(paths).ToArray(), pair =>
            {
                var target = Path.Combine(stage, pair.First);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(pair.Second, target);
            });
            var digest = _Digest(Path.Combine(stage, assembly));
            Directory.Move(stage, destination);
            using var output = File.Open(pin, FileMode.CreateNew, FileAccess.Write);
            using var writer = new StreamWriter(output);
            writer.Write(digest);
        }
        finally
        {
            if (Directory.Exists(stage)) Directory.Delete(stage, recursive: true);
        }
    }

    private static XElement[] _Entry(string work, Game game)
    {
        var digest = _Digest(Path.Combine(_Import(work, game), _Assembly(game)));
        if (File.ReadAllText(_Pin(work, game)).Trim() != digest)
            throw new InvalidDataException($"Local assembly changed for {game.Id}. Prepare that game again.");

        return [new XElement(KEY, game.Id), new XElement(VALUE, digest)];
    }

    internal static XElement Trust(string work, string[] gameIds)
    {
        if (gameIds.Length == 0 || gameIds.Distinct().Count() != gameIds.Length)
            throw new InvalidDataException(INVALID_GAME);

        var entries = gameIds.Select(id => _Entry(work, _Game(id)));
        return new XElement(ROOT, new XAttribute(VERSION, FORMAT), new XElement(DICT, entries));
    }

    internal static void Personalize(string work, string ipa, string[] gameIds)
    {
        _LocalOnly();
        var output = Path.Combine(work, OUTPUT);
        if (Path.Exists(output)) throw new IOException(MOVE_OUTPUT);

        var trust = Trust(work, gameIds);
        using var source = File.OpenRead(ipa);
        if (source.Length is <= 0 or > MAX_IPA_BYTES) throw new InvalidDataException(WRONG_IPA);

        var bytes = new byte[source.Length];
        source.ReadExactly(bytes);
        var digest = Convert.ToHexString(SHA256.HashData(bytes));
        var expected = typeof(IosTransfer).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .SingleOrDefault(item => item.Key == PREVIEW_METADATA)?.Value;
        if (digest != PREVIEW_HASH && !digest.Equals(expected, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(WRONG_IPA);

        var temporary = Path.Combine(work, Guid.NewGuid() + TEMPORARY);
        try
        {
            _Write(temporary, bytes, trust);
            File.Move(temporary, output);
        }
        finally { File.Delete(temporary); }
    }

    private static void _Write(string path, byte[] bytes, XElement trust)
    {
        using var stream = File.Open(path, FileMode.CreateNew, FileAccess.ReadWrite);
        stream.Write(bytes);
        const int start = 0;
        stream.Position = start;
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            var names = archive.Entries.Select(item => item.FullName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (names.Count != archive.Entries.Count || names.Contains(TRUST_FILE) || !names.Contains(INFO) || !names.All(_Allowed))
                throw new InvalidDataException(WRONG_IPA);

            var entry = archive.CreateEntry(TRUST_FILE);
            entry.ExternalAttributes = PIN_MODE;
            using var output = entry.Open();
            trust.Save(output);
        }

        RestoreUnixPermissions(stream);
    }

    private static bool _Allowed(string name) =>
        name.StartsWith(APP, StringComparison.Ordinal) && !name.Contains(BACKSLASH) && !name.Split(SEPARATOR).Contains(PARENT)
        && !name.Contains(SIGNATURE, StringComparison.OrdinalIgnoreCase)
        && !name.EndsWith(PROFILE, StringComparison.OrdinalIgnoreCase);

    internal static void RestoreUnixPermissions(Stream stream)
    {
        const int trailerBytes = 22, entryCount = 10, directoryOffset = 16;
        const int headerBytes = 46, creator = 5, name = 28, extra = 30, comment = 32;
        const uint trailer = 0x06054b50, central = 0x02014b50;
        const byte unix = 3;
        Span<byte> tail = stackalloc byte[trailerBytes];
        stream.Position = stream.Length - trailerBytes;
        stream.ReadExactly(tail);
        if (BinaryPrimitives.ReadUInt32LittleEndian(tail) != trailer) throw new InvalidDataException(WRONG_IPA);

        var count = BinaryPrimitives.ReadUInt16LittleEndian(tail[entryCount..]);
        stream.Position = BinaryPrimitives.ReadUInt32LittleEndian(tail[directoryOffset..]);
        var header = new byte[headerBytes];
        int Size(int offset) => BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(offset));
        Array.ForEach(Enumerable.Range(0, count).ToArray(), _ =>
        {
            var start = stream.Position;
            stream.ReadExactly(header);
            if (BinaryPrimitives.ReadUInt32LittleEndian(header) != central) throw new InvalidDataException(WRONG_IPA);

            stream.Position = start + creator;
            stream.WriteByte(unix);
            stream.Position = start + headerBytes + Size(name) + Size(extra) + Size(comment);
        });
        if (stream.Position != stream.Length - trailerBytes) throw new InvalidDataException(WRONG_IPA);
    }
}
