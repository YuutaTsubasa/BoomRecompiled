using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class HostTests
{
    internal static void SharedHostPage()
    {
        const uint guestPage = 4096, first = 0x45670000, last = 0x45673000;
        const byte marker = 87, empty = 0;
        Ctr.M.Initialize();
        Ctr.M.Map(last, guestPage);
        Ctr.M.W8(last, marker);
        Ctr.M.Map(first, guestPage);
        Equal(empty, Ctr.M.R8(first));
        Equal(marker, Ctr.M.R8(last));
    }

    internal static void LauncherDisconnect()
    {
        const string prefix = "Boom-Test-", format = "N";
        const int timeout = 5000;
        var name = prefix + Guid.NewGuid().ToString(format);
        using var ready = new ManualResetEventSlim();
        using var cancelled = new ManualResetEventSlim();
        MenuPipe game;
        using (var launcher = MenuPipe.Listen(name, notice =>
        {
            if (notice == MenuPipe.Notice.Ready) ready.Set();
        }))
        {
            game = MenuPipe.Connect(name, notice =>
            {
                if (notice == MenuPipe.Notice.Cancel) cancelled.Set();
            });
            Equal(true, game.Send(MenuPipe.Notice.Ready));
            Equal(true, ready.Wait(timeout));
        }

        using (game) Equal(true, cancelled.Wait(timeout));
    }
}
