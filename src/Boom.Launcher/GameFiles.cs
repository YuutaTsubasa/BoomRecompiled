using Boom.Formats.Ctr;
using Boom.Formats.Wiiu;

namespace Boom.Launcher;

internal sealed class GameFiles(string image, string? discKey = null, string? commonKey = null,
    string? updateFolder = null, bool original = false) : Titles.ITitleSource
{
    private const string DISC_EXTENSION = ".disckey", COMMON_FILE = "wiiu-common.key";
    private const int MAIN_PARTITION = 0;
    private const string DISC_LABEL = "disc key", COMMON_LABEL = "Wii U common key";
    private const string CODE = "code", LAUNCHER = "WiiULauncher.rpx", RPX = ".rpx";
    private const string INVALID_RPX = "Choose code/WiiULauncher.rpx inside your Rise of Lyric game folder.";

    private static readonly byte[] ROM_FS_MAGIC = "IVFC"u8.ToArray();
    public int Version { get; private set; }
    public string Image { get; } = image;
    public string? DiscKey { get; } = discKey;
    public string? CommonKey { get; } = commonKey;
    public string? UpdateFolder { get; } = updateFolder;
    public bool Original { get; } = original;
    [System.Text.Json.Serialization.JsonIgnore]
    public string? UpdateSource => Original ? WiiUContent.ORIGINAL : UpdateFolder;
    internal bool UpdateUnavailable { get; private set; }

    internal GameFiles WithUpdate(string? folder, bool useOriginal = false) =>
        new(Image, DiscKey, CommonKey, folder, useOriginal);

    internal GameFiles? ToggleUpdate(Func<string?> choose)
    {
        if (Version == WiiUContent.PATCH_VERSION) return WithUpdate(UpdateFolder, useOriginal: true);

        if (UpdateFolder != null && Directory.Exists(UpdateFolder)) return WithUpdate(UpdateFolder);

        if (WiiUContent.IsUnpacked(Image))
        {
            using var source = WiiUContent.Open(Image);
            if (source.Version == WiiUContent.PATCH_VERSION) return WithUpdate(null);
        }

        return choose() is { } folder ? WithUpdate(folder) : null;
    }

    internal GameFiles Restore(Game game)
    {
        try
        {
            Validate(game);
            return this;
        }
        catch (Exception error) when (game.WiiU && UpdateFolder != null && !Original &&
            error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            var fallback = WithUpdate(null, useOriginal: true);
            fallback.Validate(game);
            fallback.UpdateUnavailable = true;
            return fallback;
        }
    }

    internal static string? SelectedUpdate => Environment.GetEnvironmentVariable(WiiUContent.UPDATE_SETTING);
    internal static GameFiles ForWorker(string image, string? disc = null, string? common = null)
    {
        var source = SelectedUpdate;
        return source == WiiUContent.ORIGINAL ? new(image, disc, common, original: true)
            : new(image, disc, common, string.IsNullOrEmpty(source) ? null : source);
    }

    public static GameFiles FromImage(Game game, string path)
    {
        path = Path.GetFullPath(path);
        if (!game.WiiU || WiiUContent.IsUnpacked(path)) return new(path);

        if (Path.GetExtension(path).Equals(RPX, StringComparison.OrdinalIgnoreCase))
        {
            var code = Directory.GetParent(path);
            if (code?.Parent == null || !code.Name.Equals(CODE, StringComparison.OrdinalIgnoreCase) ||
                !Path.GetFileName(path).Equals(LAUNCHER, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(INVALID_RPX);

            return new(code.Parent.FullName);
        }

        var disc = Path.ChangeExtension(path, DISC_EXTENSION);
        var common = Path.Combine(Path.GetDirectoryName(path)!, COMMON_FILE);
        return new(path, File.Exists(disc) ? disc : null, File.Exists(common) ? common : null);
    }

    public void Validate(Game game)
    {
        if (game.WiiU && WiiUContent.IsUnpacked(Image))
        {
            using var content = WiiUContent.Open(Image, update: UpdateSource);
            content.VerifyProgram();
            Version = content.Version;
            return;
        }

        if (!File.Exists(Image)) throw new InvalidDataException("Image missing. Choose your ROM again.");

        if (game.WiiU)
        {
            _ValidateDisc();
            if (Original || UpdateFolder == null) return;

            using var patched = WiiUContent.Open(Image, DiscKey, CommonKey, UpdateSource);
            patched.VerifyProgram();
            Version = patched.Version;
        }
        else _ValidateCard(game);
    }

    private void _ValidateCard(Game game)
    {
        var length = new FileInfo(Image).Length;
        using var card = new Ncsd(Image);
        var (offset, size) = card.Partitions[0];
        if (size == 0 || offset + size > length) throw new InvalidDataException("Incomplete 3DS image.");

        var app = card.OpenPartition(MAIN_PARTITION);
        Version = CardProfile.Identify(game.Id, app, card.IsArchive ? null : length).Version;

        if (app.RomFsSize == 0 || app.RomFsOffset + app.RomFsSize > size)
            throw new InvalidDataException("Incomplete 3DS RomFS.");

        using var stream = File.OpenRead(Image);
        stream.Position = offset + app.RomFsOffset;
        Span<byte> magic = stackalloc byte[ROM_FS_MAGIC.Length];
        stream.ReadExactly(magic);
        if (!magic.SequenceEqual(ROM_FS_MAGIC)) throw new InvalidDataException("Invalid 3DS RomFS.");
    }

    private void _ValidateDisc()
    {
        using var image = new WuxImage(Image);
        WiiUContent.ValidateProduct(image.ReadProductCode());

        static byte[] Key(string? file, string name)
        {
            if (!KeyImport.Binary(file))
                throw new InvalidDataException($"Choose a 16-byte {name}.");

            return File.ReadAllBytes(file!);
        }

        var disc = new WudDisc(image, Key(DiscKey, DISC_LABEL));
        var (fst, _) = disc.OpenGame(Key(CommonKey, COMMON_LABEL));
        if (!fst.Files.Any(f => f.Path.Equals(WiiUContent.PROGRAM, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Missing Wii U game executable.");
    }
}
