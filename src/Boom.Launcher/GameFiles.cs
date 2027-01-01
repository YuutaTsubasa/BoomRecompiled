using Boom.Formats.Ctr;
using Boom.Formats.Wiiu;

namespace Boom.Launcher;

internal sealed class GameFiles(string image, string? discKey = null, string? commonKey = null) : Titles.ITitleSource
{
    private const string DISC_EXTENSION = ".disckey", COMMON_FILE = "wiiu-common.key";
    internal const string CARD_REQUIREMENTS = "Decrypted US or EU game    /    .cci, .3ds or base .cia";
    private const int MAIN_PARTITION = 0;
    private const string DISC_LABEL = "disc key", COMMON_LABEL = "Wii U common key";
    private const string CODE = "code", LAUNCHER = "WiiULauncher.rpx", RPX = ".rpx";
    private const string INVALID_RPX = "Choose code/WiiULauncher.rpx inside your Rise of Lyric game folder.";

    private static readonly byte[] ROM_FS_MAGIC = "IVFC"u8.ToArray();
    public int Version { get; private set; }
    public string Image { get; } = image;
    public string? DiscKey { get; } = discKey;
    public string? CommonKey { get; } = commonKey;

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
            using var content = WiiUContent.Open(Image);
            content.VerifyProgram();
            Version = content.Version;
            return;
        }

        if (!File.Exists(Image)) throw new InvalidDataException("Image missing. Choose your ROM again.");

        if (game.WiiU) _ValidateDisc();
        else _ValidateCard(game);
    }

    private void _ValidateCard(Game game)
    {
        var length = new FileInfo(Image).Length;
        using var card = new Ncsd(Image);
        var (offset, size) = card.Partitions[0];
        if (size == 0 || offset + size > length) throw new InvalidDataException("Incomplete 3DS image.");

        var app = card.OpenPartition(MAIN_PARTITION);
        _CheckCardTitle(game, app.ProgramId);
        Version = CardProfile.Identify(game.Id, app, card.IsArchive ? null : length).Version;

        if (app.RomFsSize == 0 || app.RomFsOffset + app.RomFsSize > size)
            throw new InvalidDataException("Incomplete 3DS RomFS.");

        using var stream = File.OpenRead(Image);
        stream.Position = offset + app.RomFsOffset;
        Span<byte> magic = stackalloc byte[ROM_FS_MAGIC.Length];
        stream.ReadExactly(magic);
        if (!magic.SequenceEqual(ROM_FS_MAGIC)) throw new InvalidDataException("Invalid 3DS RomFS.");
    }

    private static void _CheckCardTitle(Game game, ulong program)
    {
        var other = Game.All.FirstOrDefault(title => !title.WiiU && title.Id != game.Id &&
            CardProfile.HasProgram(title.Id, program));
        if (other != null) throw new InvalidDataException($"This is {other.Name}. Choose {game.Name} instead.");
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
