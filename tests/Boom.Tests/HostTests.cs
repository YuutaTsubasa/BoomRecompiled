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

    internal static void AndroidLauncher()
    {
        const string host = "BOOM_ANDROID", enabled = "1", prefix = "Boom Android ";
        var previous = Environment.GetEnvironmentVariable(host);
        var root = Directory.CreateTempSubdirectory(prefix);
        try
        {
            Environment.SetEnvironmentVariable(host, enabled);
            Equal(false, Library.RendererSetting);
            Array.ForEach(Game.All, game => _CheckAndroid(root.FullName, game));
        }
        finally
        {
            Environment.SetEnvironmentVariable(host, previous);
            root.Delete(true);
        }
    }

    private static void _CheckAndroid(string root, Game game)
    {
        const int native = 1;
        const string generated = "gen", bin = "bin", configuration = "Release", framework = "net11.0", extension = ".dll";
        const string code = "code.bin", header = "exheader.bin", folder = "code", rpx = "WiiULauncher.rpx";
        const string card = "image.cci", disc = "image.wux", key = "image.disckey", common = "wiiu-common.key";
        const string run = "run", play = "play", main = "--main-menu";
        const char separator = '\n';
        var library = new Library(root);
        Equal(GameRenderer.Vulkan, library.Renderer(game));
        Equal(native, library.Resolution(game));
        library.SaveLayout(game, ScreenMode.Windows);
        Equal(ScreenMode.Single, library.Layout(game));
        Equal(false, game.Layouts(library.Renderer(game)).Any(mode => mode.Separate()));

        void Missing()
        {
            var rejected = false;
            try { library.Import(game); }
            catch (InvalidOperationException ex) when (ex.Message == AndroidHost.IMPORT) { rejected = true; }

            Equal(true, rejected);
        }

        Missing();
        var dir = Path.Combine(root, game.Id);
        var build = Directory.CreateDirectory(Path.Combine(dir, generated, bin, configuration, framework));
        var dll = Path.Combine(build.FullName, game.Assembly + extension);
        File.WriteAllBytes(dll, []);
        if (game.WiiU)
        {
            File.WriteAllBytes(Path.Combine(Directory.CreateDirectory(Path.Combine(dir, folder)).FullName, rpx), []);
            File.WriteAllBytes(Path.Combine(dir, disc), []);
            Missing();
            File.WriteAllBytes(Path.Combine(dir, key), []);
            File.WriteAllBytes(Path.Combine(dir, common), []);
        }
        else
        {
            File.WriteAllBytes(Path.Combine(dir, code), []);
            File.WriteAllBytes(Path.Combine(dir, header), []);
            Missing();
            File.WriteAllBytes(Path.Combine(dir, card), []);
        }

        var files = library.Import(game);
        var info = library.Start(game, files);
        Equal(dll, info.FileName);
        Equal(Path.Combine(dir, game.WiiU ? run : play), info.WorkingDirectory);
        var args = AndroidHost.Arguments(info).Split(separator);
        Equal(true, args.SequenceEqual(info.ArgumentList));
        Equal(true, args.Contains(main));
        Equal(true, args.Contains(game.VulkanOption));
        Equal(true, args.Contains(Path.Combine(dir, game.WiiU ? disc : card)));
        File.Delete(dll);
        Missing();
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
