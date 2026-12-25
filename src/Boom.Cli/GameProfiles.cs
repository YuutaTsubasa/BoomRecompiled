using System.Security.Cryptography;
using System.Text.Json;
using Boom.Arm;
using Boom.Formats.Ctr;

namespace Boom.Cli;

internal static class GameProfiles
{
    private const string RESOURCE = "Boom.Cli.games.json";
    public const string EXECUTABLE_HASH = "executableSha256", HEADER_HASH = "headerSha256";
    private const string ENTRY_POINTS = "entryPoints";
    private const string INVALID_ENTRY = "Invalid ARM entry point in the build profile.";
    private const int HEX_RADIX = 16;

    public static JsonDocument Load()
    {
        using var source = typeof(GameProfiles).Assembly.GetManifestResourceStream(RESOURCE)
            ?? throw new InvalidDataException(RESOURCE);
        return JsonDocument.Parse(source);
    }

    public static void AddEntries(CodeImage image, ExHeader header, List<uint> seeds)
    {
        using var profiles = Load();
        var executableHash = Convert.ToHexStringLower(SHA256.HashData(image.Bytes));
        var headerHash = Convert.ToHexStringLower(SHA256.HashData(header.Raw));
        var match = profiles.RootElement.EnumerateObject().SingleOrDefault(profile =>
            profile.Value.TryGetProperty(ENTRY_POINTS, out _) &&
            profile.Value.GetProperty(EXECUTABLE_HASH).GetString() == executableHash &&
            profile.Value.GetProperty(HEADER_HASH).GetString() == headerHash);
        if (match.Value.ValueKind == JsonValueKind.Undefined) return;

        var entries = match.Value.GetProperty(ENTRY_POINTS).EnumerateArray()
            .Select(element => Convert.ToUInt32(element.GetString(), HEX_RADIX)).ToArray();
        if (!entries.All(entry => image.InText(BitHelper.Instruction(entry)) &&
            (BitHelper.Thumb(entry) || BitHelper.Aligned(entry))))
            throw new InvalidDataException(INVALID_ENTRY);

        seeds.AddRange(entries);
        Console.WriteLine($"profile {match.Name}: {entries.Length} extra entry points");
    }
}
