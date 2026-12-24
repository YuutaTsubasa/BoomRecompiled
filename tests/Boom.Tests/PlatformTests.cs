using Boom.Launcher;
using static Boom.Tests.Check;
using Inbox = System.Collections.Concurrent.BlockingCollection<Boom.Launcher.MenuPipe.Notice>;
using static Boom.Launcher.MenuPipe;

namespace Boom.Tests;

internal static class PlatformTests
{
    private const int WAIT_MS = 5000;
    private const uint ADDRESS = 0x1234FFFF, SIZE = 4;
    private const byte VALUE = 87;
    private const string PREFIX = "Boom-Test-", FORMAT = "N";
    private const byte EMPTY = 0;
    private static string _Name() => PREFIX + Guid.NewGuid().ToString(FORMAT);

    internal static void GuestMemoryMapping()
    {
        Ctr.M.Initialize();
        Wiiu.M.Initialize();
        Ctr.M.Map(ADDRESS, SIZE);
        Wiiu.M.Map(ADDRESS, SIZE);
        Ctr.M.W8(ADDRESS, VALUE);
        Wiiu.M.W8(ADDRESS + SIZE - 1, VALUE);
        Ctr.M.Map(ADDRESS, SIZE);
        Wiiu.M.Map(ADDRESS, SIZE);
        Equal(VALUE, Ctr.M.R8(ADDRESS));
        Equal(EMPTY, Wiiu.M.R8(ADDRESS));
        Equal(VALUE, Wiiu.M.R8(ADDRESS + SIZE - 1));
        Equal(EMPTY, Ctr.M.R8(ADDRESS + SIZE - 1));
    }

    internal static void MenuNotifications()
    {
        using var inbox = new Inbox();
        using var commands = new Inbox();
        var name = _Name();
        using var server = Listen(name, inbox.Add);
        using (var client = Connect(name, commands.Add))
        {
            _Exchange(client, inbox, Notice.Title);
            _Exchange(client, inbox, Notice.Parked);
            _Exchange(server, commands, Notice.Activate);
            _Exchange(client, inbox, Notice.Ready);
        }

        _Expect(inbox, Notice.Cancel);
    }

    internal static void CancelBeforeConnect()
    {
        using var commands = new Inbox();
        var name = _Name();
        using var server = Listen(name, _ => { });
        server.Send(Notice.Cancel);
        using var client = Connect(name, commands.Add);
        _Expect(commands, Notice.Cancel);
    }

    private static void _Exchange(MenuPipe sender, Inbox inbox, Notice signal)
    {
        Equal(true, sender.Send(signal));
        _Expect(inbox, signal);
    }

    private static void _Expect(Inbox inbox, Notice signal)
    {
        Equal(true, inbox.TryTake(out var actual, WAIT_MS));
        Equal(signal, actual);
    }
}
