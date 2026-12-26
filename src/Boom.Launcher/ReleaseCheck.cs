using System.Text.Json;

namespace Boom.Launcher;

internal static class ReleaseCheck
{
    private const string FEED_URL = "https://api.github.com/repos/YuutaTsubasa/BoomRecompiled/releases?per_page=100";
    private const string TAG_URL = "https://github.com/YuutaTsubasa/BoomRecompiled/releases/tag/v";
    private const string USER_AGENT = "BoomRecompiled";
    private const string DRAFT = "draft";
    private const string TAG_NAME = "tag_name";
    private const char PREFIX = 'v';
    private const int MIN_COMPONENT = 0;
    private const int PREFIX_LENGTH = 1;
    private const int VERSION_FIELDS = 3;
    private const int TIMEOUT_SECONDS = 6;
    private const int MAX_BYTES = 2_097_152;

    internal static string ReleaseUrl(Version version) => TAG_URL + version.ToString(VERSION_FIELDS);

    internal static Task<Version?> CheckAsync(Version installed, CancellationToken token) =>
        CheckAsync(installed, token, null);

    internal static async Task<Version?> CheckAsync(Version installed, CancellationToken token, HttpMessageHandler? handler)
    {
        try
        {
            using HttpClient client = new(handler ?? new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            {
                Timeout = TimeSpan.FromSeconds(TIMEOUT_SECONDS),
                MaxResponseContentBufferSize = MAX_BYTES,
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd(USER_AGENT);
            using var response = await client.GetAsync(FEED_URL, token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;

            var bytes = await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
            using var data = JsonDocument.Parse(bytes);
            if (data.RootElement.ValueKind != JsonValueKind.Array) return null;

            return data.RootElement.EnumerateArray().Select(_ParseRelease).Where(version => version > installed).Max();
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException or
            JsonException or InvalidOperationException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    private static Version? _ParseRelease(JsonElement release)
    {
        if (release.ValueKind != JsonValueKind.Object ||
            !release.TryGetProperty(DRAFT, out var draft) || draft.ValueKind != JsonValueKind.False ||
            !release.TryGetProperty(TAG_NAME, out var tag) || tag.ValueKind != JsonValueKind.String)
            return null;

        var name = tag.GetString()!;
        if (!name.StartsWith(PREFIX) || !Version.TryParse(name.AsSpan(PREFIX_LENGTH), out var version) ||
            version.Build < MIN_COMPONENT || version.Revision >= MIN_COMPONENT)
            return null;

        return name == PREFIX + version.ToString() ? version : null;
    }
}
