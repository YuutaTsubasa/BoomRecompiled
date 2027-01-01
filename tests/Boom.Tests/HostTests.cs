using System.Diagnostics;
using Boom.Launcher;
using LauncherProgram = Boom.Launcher.Program;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class HostTests
{
    private const string PROFILE_DELAY = "DOTNET_MultiCoreJitProfileWriteDelay";
    private const string LEGACY_DELAY = "COMPlus_MultiCoreJitProfileWriteDelay";
    private const string CUSTOM_DELAY = "10", EXPECTED_DELAY = "1E";

    private const string PGO = "DOTNET_TieredPGO", LEGACY_PGO = "COMPlus_TieredPGO", MESA_OVERRIDE = "MESA_LOADER_DRIVER_OVERRIDE";
    private const string DISABLED = "0", ENABLED = "1", ZINK = "zink";
    private const int DUAL_CORE = 2, SINGLE_CORE = 1, QUAD_CORE = 4;

    internal static void LyricJit()
    {
        var game = Game.All.Single(g => g.WiiU);
        var info = new ProcessStartInfo();
        var environment = info.Environment;
        environment.Clear();
        Library.ConfigureGameJit(Game.All.First(g => !g.WiiU), info, DUAL_CORE, true);
        Library.ConfigureGameJit(game, info, DUAL_CORE, false);
        Library.ConfigureGameJit(game, info, SINGLE_CORE, true);
        Library.ConfigureGameJit(game, info, QUAD_CORE, true);
        info.ArgumentList.Add(game.VulkanOption);
        Library.ConfigureGameJit(game, info, DUAL_CORE, true);
        Equal(false, environment.Any());

        info.ArgumentList.Clear();
        environment[MESA_OVERRIDE] = ZINK;
        Library.ConfigureGameJit(game, info, DUAL_CORE, true);
        Equal(false, environment.ContainsKey(PGO));
        environment.Clear();
        environment[LEGACY_PGO] = ENABLED;
        Library.ConfigureGameJit(game, info, DUAL_CORE, true);
        Equal(false, environment.ContainsKey(PGO));
        Equal(ENABLED, environment[LEGACY_PGO]);

        environment.Clear();
        Library.ConfigureGameJit(game, info, DUAL_CORE, true);
        Equal(DISABLED, environment[PGO]);
        environment[PGO] = ENABLED;
        Library.ConfigureGameJit(game, info, DUAL_CORE, true);
        Equal(ENABLED, environment[PGO]);
    }

    internal static void LevelProfileDelay()
    {
        var environment = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var game = Game.All.Single(g => g.WiiU);
        Library.ConfigureLevelProfile(Game.All.First(g => !g.WiiU), environment);
        Equal(false, environment.Any());

        environment[LEGACY_DELAY] = CUSTOM_DELAY;
        Library.ConfigureLevelProfile(game, environment);
        Equal(false, environment.ContainsKey(PROFILE_DELAY));
        environment.Clear();
        Library.ConfigureLevelProfile(game, environment);
        Equal(OperatingSystem.IsWindows() ? EXPECTED_DELAY : null, environment.GetValueOrDefault(PROFILE_DELAY));

        environment[PROFILE_DELAY] = CUSTOM_DELAY;
        Library.ConfigureLevelProfile(game, environment);
        Equal(CUSTOM_DELAY, environment[PROFILE_DELAY]);
    }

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
        const string prefix = "Boom Android ";
        var previous = MobileHost.Android;
        var root = Directory.CreateTempSubdirectory(prefix);
        try
        {
            MobileHost.Android = true;
            Equal(false, Library.RendererSetting);
            Array.ForEach(Game.All, game => _CheckMobile(root.FullName, root.FullName, game, AndroidHost.IMPORT));
            const string imports = "imports", marker = "active", first = "a", second = "b", id = "sc", token = ":test";
            var slots = Directory.CreateDirectory(Path.Combine(root.FullName, imports, id));
            Equal(Path.Combine(root.FullName, id), AndroidHost.GameDirectory(root.FullName, id));
            Array.ForEach(new[] { first, second }, slot =>
            {
                File.WriteAllText(Path.Combine(slots.FullName, marker), slot + token);
                Equal(Path.Combine(slots.FullName, slot), AndroidHost.GameDirectory(root.FullName, id));
            });
        }
        finally
        {
            MobileHost.Android = previous;
            root.Delete(true);
        }
    }

    internal static void IosLauncher()
    {
        const string prefix = "Boom iOS ", folder = "Boom", documents = "Documents", support = "Application Support";
        const string path = "In Files, put your ROM in Boom/ROMs/{0}, or a prepared import in Boom/{0}.";
        var root = Directory.CreateTempSubdirectory(prefix);
        var previous = MobileHost.IosDocuments;
        try
        {
            MobileHost.IosDocuments = Path.Combine(root.FullName, documents);
            var work = Path.Combine(root.FullName, support);
            var imports = Path.Combine(MobileHost.IosDocuments, folder);
            Equal(false, Library.RendererSetting);
            Array.ForEach(Game.All, game => _CheckMobile(work, imports, game, string.Format(path, game.Id)));
        }
        finally
        {
            MobileHost.IosDocuments = previous;
            root.Delete(true);
        }
    }

    private static void _CheckMobile(string root, string imports, Game game, string message)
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
        Equal(false, Game.Layouts.Any(mode => mode.Separate()));

        void Missing()
        {
            var rejected = false;
            try { library.Import(game); }
            catch (InvalidOperationException ex) when (ex.Message == message) { rejected = true; }

            Equal(true, rejected);
        }

        Missing();
        var dir = Path.Combine(imports, game.Id);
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
        Equal(Path.Combine(root, game.Id, game.WiiU ? run : play), info.WorkingDirectory);
        var args = info.ArgumentList;
        if (MobileHost.Ios) _CheckSession(info);
        else Equal(true, AndroidHost.Arguments(info).Split(separator).SequenceEqual(args));

        Equal(true, args.Contains(game.WiiU ? Path.Combine(dir, folder, rpx) : dir));
        Equal(true, args.Contains(main));
        Equal(true, args.Contains(game.VulkanOption));
        Equal(true, args.Contains(Path.Combine(dir, game.WiiU ? disc : card)));
        if (MobileHost.Android && game.WiiU)
        {
            const string archive = "image.wua";
            var image = Path.Combine(dir, archive);
            File.Delete(Path.Combine(dir, disc));
            File.WriteAllBytes(image, []);
            var volume = library.Import(game);
            Equal(image, volume.Image);
            Equal(true, volume.DiscKey == null && volume.CommonKey == null);
        }

        File.Delete(dll);
        Missing();
    }

    private static void _CheckSession(System.Diagnostics.ProcessStartInfo info)
    {
        const string error = "Guest startup failed.", reopen = "reopen";
        try
        {
            Equal(string.Empty, LauncherProgram.BeginSession());
            LauncherProgram.QueueGame(info);
            Equal(info, LauncherProgram.PendingGame);
            LauncherProgram.SessionMessage = error;
            LauncherProgram.GameUsed = true;
            Equal(error, LauncherProgram.BeginSession());
            Equal(null, LauncherProgram.PendingGame);
            Equal(string.Empty, LauncherProgram.BeginSession());
            var rejected = false;
            try { LauncherProgram.QueueGame(info); }
            catch (InvalidOperationException ex) when (ex.Message.Contains(reopen)) { rejected = true; }

            Equal(true, rejected);
            Equal(null, LauncherProgram.PendingGame);
        }
        finally { LauncherProgram.GameUsed = false; }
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
