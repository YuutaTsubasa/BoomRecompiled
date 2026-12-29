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

    internal static void EmbeddedPerformanceFocus()
    {
        const uint version = 1, automaticMask = 0, speed = 1;
        const int initial = 0, once = 1, twoCycles = 4, withOverride = 5;
        var automatic = new Wiiu.EmbeddedPerformance.Policy(version, automaticMask, automaticMask);
        var active = new Wiiu.EmbeddedPerformance.Policy(version, speed, automaticMask);
        var efficient = new Wiiu.EmbeddedPerformance.Policy(version, speed, speed);
        var current = automatic;
        var writes = initial;
        bool Write(Wiiu.EmbeddedPerformance.Policy next)
        {
            current = next;
            writes++;
            return true;
        }

        using (var performance = new Wiiu.EmbeddedPerformance(() => current, Write))
        {
            performance.Update(false);
            performance.Update(true);
            performance.Update(true);
            Equal(active, current);
            Equal(once, writes);
            performance.Update(false);
            Equal(automatic, current);
            performance.Update(true);
        }

        Equal(automatic, current);
        Equal(twoCycles, writes);
        using var existing = new Wiiu.EmbeddedPerformance(() => current, Write);
        current = efficient;
        existing.Update(true);
        existing.Update(false);
        Equal(twoCycles, writes);
        current = automatic;
        existing.Update(true);
        current = efficient;
        existing.Update(false);
        Equal(efficient, current);
        Equal(withOverride, writes);
    }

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
            Equal(false, library.Fullscreen);
            library.SaveFullscreen(true);
            library.SavePrompts(PromptStyle.PlayStation);
            library.SaveDisplays(game, pair);
            var reopened = new Library(work.FullName);
            Equal(true, reopened.Fullscreen);
            Equal(PromptStyle.PlayStation, reopened.Prompts);
            reopened.SaveFullscreen(false);
            Equal(false, library.Fullscreen);
            Equal(pair, reopened.Displays(game));
            Equal(default, reopened.Displays(Game.All.Last()));
            reopened.SaveDisplays(game, default);
            Equal(default, library.Displays(game));
        }
        finally { work.Delete(true); }
    }

    private static GameRenderer DefaultRenderer => Library.RequiresVulkan ? GameRenderer.Vulkan : GameRenderer.Default;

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
            Equal(DefaultRenderer, library.Renderer(game));
            library.SaveRenderer(game, GameRenderer.Zink);
            var reopened = new Library(work.FullName);
            if (Library.RequiresVulkan)
            {
                Equal(false, Library.RendererSetting);
                Equal(GameRenderer.Vulkan, reopened.Renderer(game));
                return;
            }

            reopened.ConfigureRenderer(other, info);
            Equal(inherited, info.Environment[driver]!);
            Equal(false, Library.RequestsZink(info));
            reopened.ConfigureRenderer(game, info);
            Equal(OperatingSystem.IsLinux() ? zink : inherited, info.Environment[driver]!);
            Equal(OperatingSystem.IsLinux(), Library.RequestsZink(info));
            reopened.SaveRenderer(game, GameRenderer.Default);
            Equal(DefaultRenderer, library.Renderer(game));
        }
        finally { work.Delete(true); }
    }

    internal static void VulkanLayouts()
    {
        const int forward = 1;
        Equal(ScreenMode.Windows, Library.NextLayout(ScreenMode.SideBySide, forward));
        Equal(ScreenMode.DualFullscreen, Library.NextLayout(ScreenMode.Single, -forward));
        Array.ForEach(Enum.GetValues<ScreenMode>(), mode =>
            Equal(mode, Library.NextLayout(ScreenMode.Single, (int)mode)));
    }

    internal static void NativeRenderer()
    {
        var work = Directory.CreateTempSubdirectory(PREFIX);
        try { Array.ForEach(Game.All, game => _CheckRenderer(work.FullName, game)); }
        finally { work.Delete(true); }
    }

    private static void _CheckRenderer(string root, Game game)
    {
        const string shaderc = "shaderc_shared.dll", ctr = "Boom.Ctr.Runtime.dll", wii = "Boom.Wiiu.Runtime.dll";
        const string generated = "gen", binaries = "bin", configuration = "Release", framework = "net11.0", extension = ".exe";
        const string code = "code.bin", header = "exheader.bin", folder = "code", rpx = "WiiULauncher.rpx";
        const string image = "image", disc = "disc", common = "common";
        const string wiiOption = "--vulkan-wiiu", ctrOption = "--vulkan-3ds";
        var library = new Library(root);
        var dir = Path.Combine(root, game.Id);
        var bin = Directory.CreateDirectory(Path.Combine(dir, generated, binaries, configuration, framework)).FullName;
        var exe = Path.Combine(bin, game.Assembly + (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS() ? string.Empty : extension));
        const string managed = ".dll";
        File.WriteAllBytes(exe, []);
        File.WriteAllBytes(Path.Combine(dir, code), []);
        File.WriteAllBytes(Path.Combine(dir, header), []);
        File.WriteAllBytes(Path.Combine(Directory.CreateDirectory(Path.Combine(dir, folder)).FullName, rpx), []);
        if (!game.WiiU) Equal(false, library.HasBuild(game));
        File.WriteAllBytes(Path.ChangeExtension(exe, managed), []);
        Equal(true, library.HasBuild(game));
        var files = new GameFiles(image, disc, common);
        void Reject(Action action)
        {
            var rejected = false;
            try { action(); }
            catch (InvalidOperationException) { rejected = true; }

            Equal(true, rejected);
        }

        void Select() => library.SaveRenderer(game, GameRenderer.Vulkan);
        Reject(Select);
        Equal(DefaultRenderer, library.Renderer(game));
        File.WriteAllBytes(Path.Combine(bin, game.VulkanModule), []);
        Reject(Select);
        if (!Library.RequiresVulkan) File.WriteAllBytes(Path.Combine(bin, shaderc), []);

        var runtime = game.WiiU ? wii : ctr;
        var target = Path.Combine(bin, runtime);
        File.Copy(typeof(PlatformTests).Assembly.Location, target);
        Reject(Select);
        File.Copy(Path.Combine(AppContext.BaseDirectory, runtime), target, true);
        if (Library.RequiresVulkan) _CheckMacLayout(game, library);
        Array.ForEach(Array.FindAll(Game.Layouts, mode => mode.Separate()), mode =>
        {
            library.SaveLayout(game, mode);
            Select();
            var start = new Library(root).Start(game, files);
            Equal(true, start.ArgumentList.Contains(mode.ToString()));
            Equal(Library.NativePlatform || Library.RequiresVulkan, Library.RequestsVulkan(start));
        });

        Select();
        var reopened = new Library(root);
        var info = reopened.Start(game, files);
        var native = Library.NativePlatform || Library.RequiresVulkan;
        Equal(game.WiiU, info.ArgumentList.Contains(LyricProgress.OPTION));
        Equal(false, info.ArgumentList.Contains(Wiiu.Runtime.FASTER_HUB));
        reopened.SaveFasterHub(true);
        Equal(game.WiiU, library.Start(game, files).ArgumentList.Contains(Wiiu.Runtime.FASTER_HUB));
        reopened.SaveFasterHub(false);
        Equal(false, info.ArgumentList.Contains(Wiiu.Runtime.KNUCKLES_FIX));
        Equal(false, library.NeedsKnucklesBuild(game, files.Version, dir));
        reopened.SaveKnucklesFix(true);
        Equal(game.WiiU, library.Start(game, files).ArgumentList.Contains(Wiiu.Runtime.KNUCKLES_FIX));
        Equal(game.WiiU, library.NeedsKnucklesBuild(game, files.Version, dir));
        Equal(false, library.NeedsKnucklesBuild(game, Formats.Wiiu.WiiUContent.PATCH_VERSION, dir));
        File.WriteAllText(Path.Combine(dir, Library.KNUCKLES_MARKER), string.Empty);
        Equal(false, library.NeedsKnucklesBuild(game, files.Version, dir));
        reopened.SaveKnucklesFix(false);
        Equal(native, Library.RequestsVulkan(info));
        Equal(native, info.ArgumentList.Contains(game.WiiU ? wiiOption : ctrOption));
        Equal(false, info.ArgumentList.Contains(game.WiiU ? ctrOption : wiiOption));
        if (!game.WiiU) Equal(dir, info.ArgumentList.First());

        Equal(DefaultRenderer, reopened.Renderer(Game.All.First(other => other != game)));
        File.Delete(Path.Combine(bin, shaderc));
        if (Library.NativePlatform)
        {
            Reject(() => reopened.Start(game, files));
            _CheckPackagedRenderer(root, game, exe, files);
        }

        reopened.SaveRenderer(game, GameRenderer.Default);
        SuitTests.LegacyPreference(root, library, game, files);
        Equal(Library.RequiresVulkan, Library.RequestsVulkan(library.Start(game, files)));
        if (!Library.RequiresVulkan) return;

        File.Delete(Path.Combine(bin, game.VulkanModule));
        Reject(() => reopened.Start(game, files));
    }

    private static void _CheckPackagedRenderer(string root, Game game, string exe, GameFiles files)
    {
        const string preview = "preview", vulkan = "Vulkan", shaderc = "shaderc_shared.dll";
        var app = Path.Combine(root, game.Id, preview);
        var bundle = Directory.CreateDirectory(Path.Combine(app, vulkan)).FullName;
        var library = new Library(root, app);
        var bin = Path.GetDirectoryName(exe)!;
        var driver = Path.Combine(bin, game.VulkanModule);
        var compiler = Path.Combine(bin, shaderc);
        File.WriteAllBytes(Path.Combine(bundle, game.VulkanModule), [VALUE]);
        File.WriteAllBytes(Path.Combine(bundle, shaderc), [VALUE]);
        File.WriteAllBytes(driver, [EMPTY]);
        library.SaveRenderer(game, GameRenderer.Default);
        Equal(false, Library.RequestsVulkan(library.Start(game, files)));
        File.Delete(exe);
        library.SaveRenderer(game, GameRenderer.Vulkan);
        Equal(false, File.Exists(compiler));
        Equal(EMPTY, File.ReadAllBytes(driver).Single());

        File.WriteAllBytes(exe, []);
        var reopened = new Library(root, app);
        Equal(true, Library.RequestsVulkan(reopened.Start(game, files)));
        Equal(VALUE, File.ReadAllBytes(driver).Single());
        Equal(VALUE, File.ReadAllBytes(compiler).Single());
        using var locked = File.OpenRead(driver);
        File.Delete(compiler);
        Equal(true, Library.RequestsVulkan(reopened.Start(game, files)));
        Equal(VALUE, File.ReadAllBytes(compiler).Single());
    }

    private static void _CheckMacLayout(Game game, Library library)
    {
        const string wii = "libboom_gx2.dylib", ctr = "libboom_vulkan.dylib";
        Equal(game.WiiU ? wii : ctr, game.VulkanModule);
        library.SaveLayout(game, ScreenMode.SideBySide);
        Equal(ScreenMode.SideBySide, library.Layout(game));
        library.SaveLayout(game, ScreenMode.Windows);
        Equal(ScreenMode.Windows, library.Layout(game));
        library.SaveLayout(game, ScreenMode.DualFullscreen);
        Equal(ScreenMode.DualFullscreen, library.Layout(game));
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

    internal static void SettingsRoundTrips()
    {
        using var inbox = new Inbox();
        using var commands = new Inbox();
        var name = _Name();
        using var server = Listen(name, inbox.Add);
        using var client = Connect(name, commands.Add);
        _Exchange(client, inbox, Notice.Ready);
        _Exchange(client, inbox, Notice.ToggleWindow);
        _Exchange(client, inbox, Notice.MouseCaptured);
        _Exchange(client, inbox, Notice.MouseReleased);
        _Exchange(server, commands, Notice.Fullscreen);
        _Exchange(client, inbox, Notice.Separate);
        _Exchange(client, inbox, Notice.Joined);
        _Exchange(server, commands, Notice.Windowed);
        const int repeats = 8;
        Array.ForEach(Enumerable.Range(EMPTY, repeats).ToArray(), _ =>
            Array.ForEach(Enum.GetValues<ScreenMode>(), current =>
            {
                var request = Layout(current);
                _Exchange(client, inbox, request);
                Equal(true, TryLayout(request, out var decoded));
                Equal(current, decoded);
                _Exchange(server, commands, Layout(current.Next()));
            }));
    }

    internal static void SettingsSignals()
    {
        Equal(false, TryLayout(Notice.Cancel, out _));
        Equal(false, TryLayout(Notice.Ready, out _));
        Equal(false, TryLayout(Notice.Activate, out _));
        Equal(false, TryLayout(Notice.ToggleWindow, out _));
        Equal(false, TryLayout(Notice.Fullscreen, out _));
        Equal(false, TryLayout(Notice.Windowed, out _));
        Equal(false, TryLayout(Notice.Joined, out _));
        Equal(false, TryLayout(Notice.Separate, out _));
        Equal(false, TryLayout((Notice)byte.MaxValue, out _));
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
