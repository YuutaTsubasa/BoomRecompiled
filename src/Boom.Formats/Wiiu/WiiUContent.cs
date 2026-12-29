using System.Buffers;
using System.Security.Cryptography;
using System.Text.Json;

namespace Boom.Formats.Wiiu;

public abstract class WiiUContent : IDisposable
{
    private sealed class DiscContent(WudDisc disc, Fst fst, byte[] key) : WiiUContent
    {
        public override IReadOnlyList<FstFile> Files => fst.Files;
        public override int ReadAt(FstFile file, long position, Span<byte> destination) =>
            disc.ReadAt(fst, file, key, position, destination);
        public override void Dispose() => disc.Image.Dispose();
    }

    public const int BASE_VERSION = 0;
    private const int START = 0;
    public const string PROGRAM = "/code/WiiULauncher.rpx";
    public const int PATCH_VERSION = 16;
    public const string UPDATE_SETTING = "BOOM_LYRIC_UPDATE", ORIGINAL = "original";
    private const string PROFILE = "Boom.Formats.games.json", GAME = "rol";
    private const string PRODUCT = "productCode", VERIFY_ONLY = "verifyOnly", REGION = "region", SEPARATOR = "-";
    private const string BASE_HASH = "executableSha256", UPDATE_HASH = "v16ExecutableSha256";
    private const string ARCHIVE = ".wua";
    private const int BUFFER_SIZE = 128 * 1024, MAX_PROGRAM = 128 * 1024 * 1024;

    public abstract IReadOnlyList<FstFile> Files { get; }
    public virtual FstFile Resolve(FstFile file) => file;
    public abstract int ReadAt(FstFile file, long position, Span<byte> destination);
    public abstract void Dispose();
    public virtual int Version => BASE_VERSION;

    public static bool IsUnpacked(string image) => Directory.Exists(image) ||
        image.EndsWith(ARCHIVE, StringComparison.OrdinalIgnoreCase);

    public static WiiUContent Open(string image, string? discKey = null, string? commonKey = null, string? update = null)
    {
        var automatic = string.IsNullOrEmpty(update);
        var game = _OpenSource(image, discKey, commonKey, automatic);
        if (automatic || update == ORIGINAL) return game;

        try { return TitleVolumes.Apply(game, update!); }
        catch { game.Dispose(); throw; }
    }

    private static WiiUContent _OpenSource(string image, string? discKey, string? commonKey, bool automatic)
    {
        if (Directory.Exists(image))
            return TitleVolumes.FromFolder(Path.TrimEndingDirectorySeparator(Path.GetFullPath(image)), automatic);

        if (image.EndsWith(ARCHIVE, StringComparison.OrdinalIgnoreCase)) return TitleVolumes.FromArchive(image, automatic);

        if (string.IsNullOrEmpty(discKey) || string.IsNullOrEmpty(commonKey))
            throw new InvalidDataException("The WUX requires both Wii U keys.");

        var source = new WuxImage(image);
        try
        {
            var disc = new WudDisc(source, File.ReadAllBytes(discKey));
            var (fst, key) = disc.OpenGame(File.ReadAllBytes(commonKey));
            return new DiscContent(disc, fst, key);
        }
        catch
        {
            source.Dispose();
            throw;
        }
    }

    public void CopyTo(FstFile file, Stream output)
    {
        file = Resolve(file);
        var buffer = ArrayPool<byte>.Shared.Rent(BUFFER_SIZE);
        try
        {
            _CopyRange(file, output, buffer, START, file.Size);
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }

    private void _CopyRange(FstFile file, Stream output, byte[] buffer, long start, long length)
    {
        if (length > BUFFER_SIZE)
        {
            const int halves = 2;
            var split = length / halves;
            _CopyRange(file, output, buffer, start, split);
            _CopyRange(file, output, buffer, start + split, length - split);
            return;
        }

        var chunk = buffer.AsSpan(START, (int)length);
        if (ReadAt(file, start, chunk) != length) throw new EndOfStreamException("Incomplete Wii U file.");

        output.Write(chunk);
    }

    public FstFile Executable
    {
        get
        {
            var rpx = Files.FirstOrDefault(f => f.Path.Equals(PROGRAM, StringComparison.OrdinalIgnoreCase));
            if (rpx.Size is <= 0 or > MAX_PROGRAM) throw new InvalidDataException("Missing or invalid WiiULauncher.rpx.");

            return rpx;
        }
    }

    private static JsonDocument _Profiles()
    {
        using var stream = typeof(WiiUContent).Assembly.GetManifestResourceStream(PROFILE)
            ?? throw new InvalidDataException(PROFILE);
        return JsonDocument.Parse(stream);
    }

    public static void ValidateProduct(string product)
    {
        using var profiles = _Profiles();
        var game = profiles.RootElement.GetProperty(GAME);
        bool Matches(JsonElement disc) =>
            product.StartsWith(disc.GetProperty(PRODUCT).GetString() + SEPARATOR, StringComparison.Ordinal);
        if (!Matches(game))
        {
            var match = game.GetProperty(VERIFY_ONLY).EnumerateArray().FirstOrDefault(Matches);
            throw new InvalidDataException(match.ValueKind == JsonValueKind.Undefined
                ? "Choose the US Rise of Lyric WUX."
                : $"{match.GetProperty(REGION).GetString()} WUX detected. Only the US release is playable.");
        }
    }

    public static string ExpectedHash(int version)
    {
        using var profiles = _Profiles();
        var property = version switch
        {
            BASE_VERSION => BASE_HASH,
            PATCH_VERSION => UPDATE_HASH,
            _ => throw new InvalidDataException("Unsupported Rise of Lyric version.")
        };
        return profiles.RootElement.GetProperty(GAME).GetProperty(property).GetString()!;
    }

    public void VerifyProgram()
    {
        using var hash = SHA256.Create();
        using var sink = new CryptoStream(Stream.Null, hash, CryptoStreamMode.Write);
        CopyTo(Executable, sink);
        sink.FlushFinalBlock();
        if (Convert.ToHexStringLower(hash.Hash!) != ExpectedHash(Version))
            throw new InvalidDataException($"Unsupported Rise of Lyric v{Version} executable. Check the US game and update.");
    }
}
