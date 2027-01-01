using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class OnlineMenuTests
{
    internal static void LaunchChoices()
    {
        const int next = 1;
        const string setting = "BOOM_REMOTE_PLAY", open = "BOOM_REMOTE_OPEN", port = "7845", enabled = "1";
        const string guest = "Boom.Remote.html";
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var library = new Library(root.FullName);
            var lyric = Array.FindIndex(Game.All, game => game.WiiU);
            var pages = new ExtraPages(lyric, root.FullName, null, null, library);
            pages.Select(Array.IndexOf(pages.Sections, ExtraSection.Online));
            var environment = new Dictionary<string, string?>();
            Equal(RoomAction.Local, pages.Room);
            Equal(false, pages.ConfigureRoom(environment));
            Equal(false, environment.ContainsKey(setting));
            pages.Move(next, true, false, false);
            Equal(RoomAction.Create, pages.Room);
            Equal(true, pages.ConfigureRoom(environment));
            Equal(port, environment[setting]);
            Equal(enabled, environment[open]);
            pages.Move(-next, true, false, false);
            Equal(true, pages.ConfigureRoom(environment));
            Equal(false, environment.ContainsKey(setting));
            Equal(false, environment.ContainsKey(open));

            var unbound = new ExtraPages(lyric, null, null, null, library);
            unbound.Select(Array.IndexOf(unbound.Sections, ExtraSection.Online));
            Equal(false, unbound.Actionable);
            unbound.Move(-next, true, false, false);
            Equal(RoomAction.Join, unbound.Room);
            Equal(true, unbound.Actionable);
            Equal(false, unbound.ConfigureRoom(environment));
            using var source = typeof(OnlineMenuTests).Assembly.GetManifestResourceStream(guest)!;
            var uri = new Uri(library.GuestPage(source));
            Equal(true, uri.IsFile);
            using var expected = new StreamReader(typeof(OnlineMenuTests).Assembly.GetManifestResourceStream(guest)!);
            Equal(expected.ReadToEnd(), File.ReadAllText(uri.LocalPath));
            var overlay = new ExtraPages(lyric, null, null, null, library, inGame: true);
            Equal(false, overlay.Sections.Contains(ExtraSection.Online));
            Array.ForEach(Game.Indices, i =>
                Equal(Game.All[i].WiiU, new ExtraPages(i, null, null, null, library).Sections.Contains(ExtraSection.Online)));
        }
        finally { root.Delete(true); }
    }
}
