using System.Net;
using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class ReleaseCheckTests
{
    private sealed class Feed(Task<HttpResponseMessage> response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Equal(HttpMethod.Get, request.Method);
            Equal(EXPECTED_FEED, request.RequestUri?.AbsoluteUri);
            Equal(null, request.Headers.Authorization);
            Equal(null, request.Content);
            return response;
        }
    }

    private const string EXPECTED_FEED = "https://api.github.com/repos/YuutaTsubasa/BoomRecompiled/releases?per_page=100";
    private const string EXPECTED_URL = "https://github.com/YuutaTsubasa/BoomRecompiled/releases/tag/v0.1.10";
    private const string CURRENT = "0.1.8";
    private const string NEWER = "0.1.10";
    private const string RELEASES = """
        [
          {"draft":true,"tag_name":"v1.0.0"},
          {"draft":false,"prerelease":true,"tag_name":"v0.1.10","html_url":"https://example.invalid/"},
          {"draft":false,"tag_name":"v0.1.9"},
          {"draft":false,"tag_name":"v1.2.3.4"},
          {"draft":false,"tag_name":"v1.2"},
          {"draft":false,"tag_name":"v1.2.3-beta"},
          {"draft":false,"tag_name":"1.2.3"},
          {"draft":false,"tag_name":"v+1.2.3"},
          {"draft":false,"tag_name":"v1.2.3 "},
          {"draft":false,"tag_name":42},
          {"tag_name":"v1.2.3"},
          null
        ]
        """;
    private const string BROKEN = "[";
    private const string INVALID_SURROGATE = """[{"draft":false,"tag_name":"v1.2.3\uD800"}]""";
    private const string WRONG_SHAPE = "{}";
    private const int OVERSIZE = 2097153;

    internal static void PublishedReleases()
    {
        var update = _Query(_Json(RELEASES));
        Equal(new Version(NEWER), update);
        Equal(EXPECTED_URL, ReleaseCheck.ReleaseUrl(update!));
        Equal(null, _Query(_Json(RELEASES), NEWER));
    }

    internal static void Unavailable()
    {
        Equal(null, _Query(Task.FromException<HttpResponseMessage>(new HttpRequestException())));
        Equal(null, _Query(Task.FromException<HttpResponseMessage>(new TaskCanceledException())));
        Equal(null, _Query(Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden))));
        Equal(null, _Query(Task.FromResult(new HttpResponseMessage(HttpStatusCode.Redirect))));
        Equal(null, _Query(_Json(BROKEN)));
        Equal(null, _Query(_Json(INVALID_SURROGATE)));
        Equal(null, _Query(_Json(WRONG_SHAPE)));
        Equal(null, _Query(_Json(RELEASES.PadRight(OVERSIZE))));
    }

    private static Task<HttpResponseMessage> _Json(string payload) =>
        Task.FromResult(new HttpResponseMessage { Content = new StringContent(payload) });

    private static Version? _Query(Task<HttpResponseMessage> response, string installed = CURRENT) =>
        ReleaseCheck.CheckAsync(new Version(installed), CancellationToken.None, new Feed(response)).GetAwaiter().GetResult();
}
