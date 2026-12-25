using System.Diagnostics;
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

    internal static void GpuShutdown()
    {
        const int none = 0, once = 1;
        int presents = none, nested = none, late = none, failures = none;
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var queue = new Ctr.Gpu.GpuQueue(() => presents++, _ => failures++);
        var worker = new Thread(queue.Run) { IsBackground = true };
        worker.Start();
        var caller = Task.Run(() => queue.Invoke(() =>
        {
            entered.Set();
            if (release.Wait(WAIT_MS))
            {
                queue.Invoke(() => nested++);
                throw new InvalidOperationException();
            }
        }));
        Equal(true, entered.Wait(WAIT_MS));
        queue.PostPresent();
        queue.PostPresent();
        queue.Complete();
        release.Set();
        Equal(true, caller.Wait(WAIT_MS));
        Equal(true, worker.Join(WAIT_MS));
        queue.PostPresent();
        Equal(true, Task.Run(() => queue.Invoke(() => late++)).Wait(WAIT_MS));
        Equal(once, presents);
        Equal(once, nested);
        Equal(once, failures);
        Equal(none, late);
    }

    internal static void PerGameDisplays()
    {
        const int main = 2, touch = 1;
        var work = Directory.CreateTempSubdirectory(PREFIX);
        try
        {
            var library = new Library(work.FullName);
            var game = Game.All.First();
            var pair = new DisplayPair(main, touch);
            library.SaveDisplays(game, pair);
            var reopened = new Library(work.FullName);
            Equal(pair, reopened.Displays(game));
            Equal(default, reopened.Displays(Game.All.Last()));
            reopened.SaveDisplays(game, default);
            Equal(default, library.Displays(game));
        }
        finally { work.Delete(true); }
    }

    internal static void PerGameRenderer()
    {
        const string driver = "MESA_LOADER_DRIVER_OVERRIDE", inherited = "existing", zink = "zink";
        var work = Directory.CreateTempSubdirectory(PREFIX);
        try
        {
            var library = new Library(work.FullName);
            var game = Game.All.First();
            var other = Game.All.Last();
            var info = new ProcessStartInfo();
            info.Environment[driver] = inherited;
            Equal(false, library.UseZink(game));
            library.SaveZink(game, true);
            var reopened = new Library(work.FullName);
            reopened.ConfigureRenderer(other, info);
            Equal(inherited, info.Environment[driver]!);
            Equal(false, Library.RequestsZink(info));
            reopened.ConfigureRenderer(game, info);
            Equal(OperatingSystem.IsLinux() ? zink : inherited, info.Environment[driver]!);
            Equal(OperatingSystem.IsLinux(), Library.RequestsZink(info));
            reopened.SaveZink(game, false);
            Equal(false, library.UseZink(game));
        }
        finally { work.Delete(true); }
    }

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
