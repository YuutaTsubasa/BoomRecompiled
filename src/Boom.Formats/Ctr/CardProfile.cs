using System.Security.Cryptography;
using System.Text.Json;

namespace Boom.Formats.Ctr;

public readonly record struct CardProfile(string Name, int Version, ulong Program, long Size, string Header, string Digest, bool European)
{
    private const string RESOURCE = "Boom.Formats.games.json", PROGRAM = "programId", VERSION = "buildVersion";
    private const string SIZE = "imageSize", HEADER = "headerSha256", IMAGE = "imageSha256", REGION = "region", EUROPE = "EU";
    private const string SEPARATOR = "-", UNSUPPORTED = "Unsupported 3DS version. Choose a supported decrypted US or EU image.";
    private const int HEX = 16, ORIGINAL = 0;
    private static readonly CardProfile[] PROFILES = _Load();

    private static CardProfile[] _Load()
    {
        using var stream = typeof(CardProfile).Assembly.GetManifestResourceStream(RESOURCE) ?? throw new InvalidDataException(RESOURCE);
        using var data = JsonDocument.Parse(stream);
        return data.RootElement.EnumerateObject().Where(p => p.Value.TryGetProperty(PROGRAM, out _))
            .Select(p => new CardProfile(p.Name, p.Value.TryGetProperty(VERSION, out var v) ? v.GetInt32() : ORIGINAL,
                Convert.ToUInt64(p.Value.GetProperty(PROGRAM).GetString(), HEX), p.Value.GetProperty(SIZE).GetInt64(),
                p.Value.GetProperty(HEADER).GetString()!, p.Value.GetProperty(IMAGE).GetString()!,
                p.Value.GetProperty(REGION).GetString() == EUROPE)).ToArray();
    }

    private bool _Matches(string game) => Name == game || Name.StartsWith(game + SEPARATOR, StringComparison.Ordinal);

    public static CardProfile Get(string game, int version = ORIGINAL) =>
        _Require(PROFILES.SingleOrDefault(p => p._Matches(game) && p.Version == version));

    public static CardProfile Find(string game, ulong program, long size, string header) =>
        _Require(PROFILES.SingleOrDefault(p => p._Matches(game) && p.Program == program && p.Size == size && p.Header == header));

    private static CardProfile _Require(CardProfile profile) =>
        profile.Name == null ? throw new InvalidDataException(UNSUPPORTED) : profile;

    public static CardProfile Identify(string game, Ncch app, long size)
    {
        if (!app.NoCrypto) throw new InvalidDataException("Choose a decrypted .cci or .3ds image.");

        var header = Convert.ToHexStringLower(SHA256.HashData(app.ReadExHeader().Raw));
        return Find(game, app.ProgramId, size, header);
    }
}
