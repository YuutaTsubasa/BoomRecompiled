using System.Security.Cryptography;
using System.Text.Json;
using Boom.Formats.Ctr;
using Boom.Formats.Wiiu;

namespace Boom.Cli;

public static class GamePreparation
{
    private static readonly string[] CI_VARIABLES = ["CI", "GITHUB_ACTIONS", "TF_BUILD", "JENKINS_URL"];
    private const string ASSEMBLY = "assembly", REGION = "region", WII_U = "rol", CRYSTAL = "sc", FIRE = "fi";
    private const string IMAGE_SIZE = "imageSize", IMAGE_HASH = "imageSha256", GENERATED = "gen";
    private const string LOCAL_ONLY = "Game preparation is local only. Never send an image or keys to CI.";
    private const string EMPTY_REQUIRED = "Game preparation requires an empty directory.";
    private const string UNSUPPORTED = "Choose a supported game.";

    private const string PROGRAM = "code/WiiULauncher.rpx";
    private const string MOBILE_DISC = "Mobile export requires the WUX and both Wii U keys.";
    private const string CHANGED = "Game version changed. Select your game again.";

    public static string Emit(string id, string image, string? discKey, string? commonKey, string destination,
        bool mobile = false, int? version = null, string? update = null)
    {
        if (CI_VARIABLES.Any(name => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name))))
            throw new InvalidOperationException(LOCAL_ONLY);

        id = id.ToLowerInvariant();
        using var profiles = GameProfiles.Load();
        if (id is not (WII_U or CRYSTAL or FIRE)) throw new ArgumentException(UNSUPPORTED, nameof(id));

        var name = id == WII_U ? id : CardProfile.Get(id, version.GetValueOrDefault()).Name;
        var profile = profiles.RootElement.GetProperty(name);

        if (Directory.Exists(destination) && Directory.EnumerateFileSystemEntries(destination).Any())
            throw new IOException(EMPTY_REQUIRED);

        var assembly = profile.GetProperty(ASSEMBLY).GetString()!;
        var gen = Path.Combine(destination, GENERATED);
        if (id == WII_U && WiiUContent.IsUnpacked(image))
        {
            if (mobile) throw new InvalidDataException(MOBILE_DISC);

            PrepareVolume(image, destination, version, update);
            WiiuCommands.PpcEmit(Path.Combine(destination, PROGRAM), gen, splitBuild: true);
            return assembly;
        }

        using var source = File.OpenRead(image);
        _VerifyImage(id, version, source, profile);
        Console.WriteLine($"Verified {assembly} ({profile.GetProperty(REGION).GetString()}) image.");
        if (id == WII_U && !mobile && version == WiiUContent.PATCH_VERSION)
        {
            PrepareVolume(image, destination, version, update, discKey, commonKey);
            WiiuCommands.PpcEmit(Path.Combine(destination, PROGRAM), gen, splitBuild: true);
        }
        else if (id == WII_U) _EmitDisc(source.Name, discKey, commonKey, destination, gen, profile, mobile);
        else _EmitCard(source.Name, destination, gen, profile, assembly);
        return assembly;
    }

    private static void _VerifyImage(string id, int? version, FileStream source, JsonElement profile)
    {
        if (id == WII_U)
        {
            if (source.Length != profile.GetProperty(IMAGE_SIZE).GetInt64())
                throw new InvalidDataException($"Unexpected image size for {id}. Check the version and image format.");

            _Verify(source, profile, IMAGE_HASH, id);
        }
        else CardProfile.Get(id, version.GetValueOrDefault()).Verify(source.Name);
    }

    internal static int VerifyArchive(string game, string path)
    {
        const int application = 0, success = 0, failure = 1;
        try
        {
            using var card = new Ncsd(path);
            if (!card.IsArchive) throw new InvalidDataException("Choose a decrypted CIA.");

            var profile = CardProfile.Identify(game, card.OpenPartition(application), imageSize: null);
            profile.Verify(card);
            Console.WriteLine(profile.Name);
            return success;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            Console.Error.WriteLine(ex.Message);
            return failure;
        }
    }

    internal static int PrepareVolume(string image, string? destination, int? version = null,
        string? update = null, string? disc = null, string? common = null)
    {
        if (CI_VARIABLES.Any(name => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(name))))
            throw new InvalidOperationException(LOCAL_ONLY);

        const int success = 0;
        using var source = WiiUContent.Open(image, disc, common, update);
        if (version != null && version != source.Version) throw new InvalidDataException(CHANGED);

        if (destination == null)
        {
            source.VerifyProgram();
            Console.WriteLine(source.Version);
            return success;
        }

        var path = Path.Combine(destination, PROGRAM);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var data = new MemoryStream((int)source.Executable.Size);
        source.CopyTo(source.Executable, data);
        if (Convert.ToHexStringLower(SHA256.HashData(data.GetBuffer().AsSpan()[..(int)data.Length])) != WiiUContent.ExpectedHash(source.Version))
            throw new InvalidDataException(CHANGED);

        using var output = File.Create(path);
        data.WriteTo(output);
        Console.WriteLine($"Verified Rise of Lyric (US) v{source.Version} executable.");
        return success;
    }

    private static void _Verify(Stream file, JsonElement profile, string field, string label)
    {
        if (Convert.ToHexStringLower(SHA256.HashData(file)) != profile.GetProperty(field).GetString())
            throw new InvalidDataException($"{label} SHA-256 mismatch. Check your image and game selection.");
    }

    private static void _EmitCard(string path, string dir, string gen, JsonElement profile, string assembly)
    {
        const string executable = "3DS executable", extendedHeader = "3DS extended header";
        Commands.Extract(path, dir, romfs: false, listFiles: false);
        using var code = File.OpenRead(Path.Combine(dir, Commands.EXECUTABLE));
        using var header = File.OpenRead(Path.Combine(dir, Commands.EX_HEADER));
        _Verify(code, profile, GameProfiles.EXECUTABLE_HASH, executable);
        _Verify(header, profile, GameProfiles.HEADER_HASH, extendedHeader);
        Commands.Scan(dir, gen, assembly);
    }

    private static void _EmitDisc(string path, string? discKey, string? commonKey, string dir, string gen, JsonElement profile, bool mobile)
    {
        const string extension = ".disckey", commonFile = "wiiu-common.key", executable = "Wii U executable";
        const string relative = "code/WiiULauncher.rpx", launcher = "/" + relative;
        if (string.IsNullOrEmpty(discKey)) discKey = Path.ChangeExtension(path, extension);
        if (string.IsNullOrEmpty(commonKey)) commonKey = Path.Combine(Path.GetDirectoryName(path)!, commonFile);
        using var image = new WuxImage(path);
        var disc = new WudDisc(image, _ReadKey(discKey));
        var (files, key) = disc.OpenGame(_ReadKey(commonKey));
        var file = files.Files.Single(f => f.Path.Equals(launcher, StringComparison.OrdinalIgnoreCase));
        var rpx = Path.Combine(dir, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(rpx)!);
        using (var output = File.Create(rpx)) disc.ReadFile(files, file, key, output);
        using var code = File.OpenRead(rpx);
        _Verify(code, profile, GameProfiles.EXECUTABLE_HASH, executable);
        WiiuCommands.PpcEmit(rpx, gen, splitBuild: true, mobile: mobile);
    }

    private static byte[] _ReadKey(string path)
    {
        const int keyBytes = 16;
        const string invalid = "A Wii U key must be a 16-byte binary file.";
        using var file = File.OpenRead(path);
        if (file.Length != keyBytes) throw new InvalidDataException(invalid);

        var key = new byte[keyBytes];
        file.ReadExactly(key);
        return key;
    }
}
