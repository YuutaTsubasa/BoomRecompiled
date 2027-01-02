using Boom.Launcher;
using Boom.Wiiu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class OnlineMenuTests
{
    internal static void LaunchChoices()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var library = new Library(root.FullName);
            var lyric = Array.FindIndex(Game.All, game => game.WiiU);
            var pages = new ExtraPages(lyric, root.FullName, null, null, library);
            pages.Select(Array.IndexOf(pages.Sections, ExtraSection.Online));
            _Choices(pages);
            pages.NeedsBuild = true;
            _Blocked(pages);

            var unbound = new ExtraPages(lyric, null, null, null, library);
            unbound.Select(Array.IndexOf(unbound.Sections, ExtraSection.Online));
            _Blocked(unbound);
            var overlay = new ExtraPages(lyric, null, null, null, library, inGame: true);
            Equal(false, overlay.Sections.Contains(ExtraSection.Online));
            Array.ForEach(Game.Indices, i =>
                Equal(Game.All[i].WiiU, new ExtraPages(i, null, null, null, library).Sections.Contains(ExtraSection.Online)));
        }
        finally { root.Delete(true); }
    }

    private static void _Blocked(ExtraPages pages)
    {
        pages.SelectRow((int)RoomAction.Local);
        Equal(pages.Bound, pages.Actionable);
        Array.ForEach(new[] { RoomAction.Create, RoomAction.Join }, room =>
        {
            pages.SelectRow((int)room);
            Equal(false, pages.Actionable);
            bool read = false;
            Equal(false, pages.ConfigureRoom(new Dictionary<string, string?>(), () => { read = true; return null; }));
            Equal(false, read);
        });
    }

    private static void _Choices(ExtraPages pages)
    {
        const int next = 1, empty = 0, single = 1, pinLength = 64, keyBytes = 32;
        const string host = "BOOM_LAN_HOST", join = "BOOM_LAN_JOIN", enabled = "1", stale = "stale";
        const string prefix = "boom-lc-lan-v1~", endpoint = "192.168.1.5:12345~", publicAddress = "192.0.2.1:12345~";
        const string separator = "~", other = "boom-fi-v1~", newline = "\r\n";
        const char digit = 'A';
        var credentials = new string(digit, pinLength) + separator + Convert.ToBase64String(new byte[keyBytes]);
        var code = prefix + endpoint + credentials;
        int reads = empty;
        string ReadClipboard()
        {
            reads++;
            return code + newline;
        }

        var environment = new Dictionary<string, string?> { [host] = stale, [join] = stale };
        Equal(RoomAction.Local, pages.Room);
        Equal(true, pages.ConfigureRoom(environment, ReadClipboard));
        Equal(empty, environment.Count);
        pages.Move(next, true, false, false);
        Equal(RoomAction.Create, pages.Room);
        Equal(true, pages.ConfigureRoom(environment, ReadClipboard));
        Equal(empty, reads);
        Equal(single, environment.Count);
        Equal(enabled, environment[host]);
        pages.Move(next, true, false, false);
        Equal(RoomAction.Join, pages.Room);
        Equal(true, pages.ConfigureRoom(environment, ReadClipboard));
        Equal(single, reads);
        Equal(single, environment.Count);
        Equal(code, environment[join]);
        string?[] invalid = [null, string.Empty, stale, prefix, prefix + endpoint, prefix + publicAddress + credentials,
            other + endpoint + credentials, code + separator, code + newline + code];
        Array.ForEach(invalid, text =>
        {
            Equal(false, pages.ConfigureRoom(environment, () => text));
            Equal(empty, environment.Count);
        });
        Equal(false, LanRoom.ValidInvite(code + newline));
    }
}
