using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Boom.Formats;
using Boom.Formats.Ctr;
using Boom.Formats.Wiiu;

namespace Boom.Launcher;

internal sealed partial class Library(string work, string? appDirectory = null)
{
    private const string VERSION_SUFFIX = "-v";
    private const string SETTINGS_DIRECTORY = "launcher", TEMPORARY_EXTENSION = ".tmp";
    private const string KEY_DIRECTORY = "keys";
    private const string WII_RUN_DIRECTORY = "run", CTR_RUN_DIRECTORY = "play", IOS_IMPORT_MARKER = "{}";
    private const string TITLE_FILE = "launcher-title.bmp", GENERATED_DIRECTORY = "gen";
    private const string BINARY_DIRECTORY = "bin", BUILD_TYPE = "Release", FRAMEWORK = "net11.0";
    private const string EXE_EXTENSION = ".exe", READY_DIRECTORY = "ready", COMPLETION_FILE = "complete.txt";
    private const string ASSEMBLY_EXTENSION = ".dll", STAMP_SEPARATOR = "/", SYMBOLS_EXTENSION = ".pdb";
    private const string ALL_FILES = "*", CODE_DIRECTORY = "code", RPX_FILE = "WiiULauncher.rpx";
    private const string CODE_FILE = "code.bin", HEADER_FILE = "exheader.bin", RPX_OPTION = "--rpx";
    private const string WUX_OPTION = "--wux", DISC_OPTION = "--disc-key", COMMON_OPTION = "--common-key";
    private const string CCI_OPTION = "--cci", MENU_OPTION = "--main-menu";
    private const string RESOLUTION_OPTION = "--resolution-scale", PREVIEW_OPTION = "--title-preview";
    private const string LOG_OPTION = "--log", LOG_FILE = "play.log", BINDING_EXTENSION = ".json";
    private const string LAYOUT_EXTENSION = ".layout", SCALE_EXTENSION = ".scale";
    private const string RENDERER_EXTENSION = ".renderer", ZINK = "zink", DEFAULT_DRIVER = "default";
    private const string NATIVE = "vulkan";
    private const string VULKAN_TYPE = "Vulkan", OPEN_METHOD = "Open", ATTACH_METHOD = "AttachWindow";
    private const string INSTALL_NATIVE = "Vulkan files missing. Extract the full Windows preview or use OpenGL.";
    private const string MAC_BUNDLE = "Vulkan", MOLTEN = "libMoltenVK.dylib", GLSLANG = "libglslang.dylib";
    private const string EXTRACT_MAC = "Vulkan files missing. Extract the complete Mac preview into a new folder.";
    private const string INSTALL_MAC = "Run ./tools/build-macos.sh install to install the MoltenVK renderer.";
    private const string REBUILD_MAC = "Rebuild the game runtime for MoltenVK.";
    private const string REBUILD_NATIVE = "Rebuild the game runtime for Vulkan, or choose OpenGL.";
    private const string MESA_DRIVER = "MESA_LOADER_DRIVER_OVERRIDE";
    private const int MIN_SCALE = 1, MAX_SCALE = 4, DEFAULT_SCALE = 3;

    private const string MOD_DIRECTORY = "Mods";
    internal ModLibrary Mods(Game game) => new(Path.Combine(work, MOD_DIRECTORY, game.Assembly), game.Id);

    internal string ControlPath(Game? game) =>
        Path.GetFullPath(Path.Combine(work, SETTINGS_DIRECTORY, (game?.Id ?? SETTINGS_DIRECTORY) + ControlMap.EXTENSION));
    private string _Binding(Game game) => Path.Combine(work, SETTINGS_DIRECTORY, game.Id + BINDING_EXTENSION);
    internal KeyImport NewKeyImport() => new(Path.Combine(work, SETTINGS_DIRECTORY, KEY_DIRECTORY));
    private string _DisplaysPath(Game game) => Path.GetFullPath(Path.Combine(work, SETTINGS_DIRECTORY, game.Id + DisplayPair.EXTENSION));
    public DisplayPair Displays(Game game) => DisplayPair.Load(_DisplaysPath(game));
    public void SaveDisplays(Game game, DisplayPair pair) => pair.Save(_DisplaysPath(game));

    public ScreenMode Layout(Game game)
    {
        var mode = ScreenLayout.Parse(_ReadSetting(game, LAYOUT_EXTENSION));
        return mode.Separate() && MobileHost.Active ? ScreenMode.Single : mode;
    }

    private static int DefaultScale => MobileHost.Active ? MIN_SCALE : DEFAULT_SCALE;
    public int Resolution(Game game) =>
        int.TryParse(_ReadSetting(game, SCALE_EXTENSION), out var n) && n is >= MIN_SCALE and <= MAX_SCALE ? n : DefaultScale;
    public void SaveLayout(Game game, ScreenMode mode) => _SaveSetting(game, LAYOUT_EXTENSION, mode.ToString());
    public void SaveResolution(Game game, int scale) => _SaveSetting(game, SCALE_EXTENSION, scale.ToString());
    internal static bool RequiresVulkan => MobileHost.Active || OperatingSystem.IsMacOS() && RuntimeInformation.ProcessArchitecture == Architecture.Arm64;
    internal static bool NativePlatform => OperatingSystem.IsWindows() && RuntimeInformation.ProcessArchitecture == Architecture.X64;
    internal static bool RendererSetting => !MobileHost.Active && (NativePlatform || OperatingSystem.IsLinux());
    internal static GameRenderer Alternative => NativePlatform ? GameRenderer.Vulkan : GameRenderer.Zink;

    internal static ScreenMode NextLayout(ScreenMode current, int delta)
    {
        var modes = Game.Layouts;
        return modes[((int)current + delta + modes.Length) % modes.Length];
    }

    public GameRenderer Renderer(Game game) => RequiresVulkan ? GameRenderer.Vulkan : _ReadSetting(game, RENDERER_EXTENSION) switch
    {
        NATIVE when NativePlatform => GameRenderer.Vulkan,
        ZINK when OperatingSystem.IsLinux() => GameRenderer.Zink,
        _ => GameRenderer.Default
    };

    public void SaveRenderer(Game game, GameRenderer renderer)
    {
        if (renderer == GameRenderer.Vulkan)
        {
            var version = !LocalBuild.Portable && !MobileHost.Active ? Load(game)?.Version ?? WiiUContent.BASE_VERSION : WiiUContent.BASE_VERSION;
            var (_, exe) = _BuildTarget(game, version);
            _CheckVulkan(game, exe, launching: false);
        }

        _SaveSetting(game, RENDERER_EXTENSION, renderer switch
        {
            GameRenderer.Vulkan => NATIVE,
            GameRenderer.Zink => ZINK,
            _ => DEFAULT_DRIVER
        });
    }

    private void _CheckVulkan(Game game, string exe, bool launching)
    {
        if (MobileHost.Active) return;

        var app = appDirectory ?? AppContext.BaseDirectory;
        if (game.UsesHost(exe) && RequiresVulkan)
        {
            var dir = Path.Combine(app, MAC_BUNDLE);
            string[] modules = [game.VulkanModule, MOLTEN, GLSLANG];
            if (!modules.All(name => File.Exists(Path.Combine(dir, name)))) throw new InvalidOperationException(EXTRACT_MAC);

            return;
        }

        var bundle = WindowsVulkan.Bundle(app, game);
        if (game.UsesHost(exe))
        {
            if (bundle == null) throw new InvalidOperationException(INSTALL_NATIVE);

            return;
        }

        _CheckExternalRuntime(game, exe, launching, bundle);
    }

    private void _CheckExternalRuntime(Game game, string exe, bool launching, string? bundle)
    {
        if (bundle != null && !launching && !File.Exists(exe)) return;

        var bin = Path.GetDirectoryName(exe)!;
        var installed = RequiresVulkan ? File.Exists(Path.Combine(bin, game.VulkanModule)) : WindowsVulkan.Installed(bin, game);
        if (bundle == null && !installed) throw new InvalidOperationException(RequiresVulkan ? INSTALL_MAC : INSTALL_NATIVE);

        var rebuild = RequiresVulkan ? REBUILD_MAC : REBUILD_NATIVE;

        try
        {
            var method = game.WiiU && Layout(game).Separate() ? ATTACH_METHOD : OPEN_METHOD;
            if (!game.RuntimeSupports(exe, VULKAN_TYPE, method)) throw new InvalidOperationException(rebuild);
        }
        catch (BadImageFormatException ex) { throw new InvalidOperationException(rebuild, ex); }

        if (!launching || bundle == null) return;

        WindowsVulkan.Deploy(bundle, bin, game);
    }

    internal static bool RequestsVulkan(ProcessStartInfo info) =>
        Game.All.Any(game => info.ArgumentList.Contains(game.VulkanOption));
    internal static bool RequestsZink(ProcessStartInfo info) =>
        OperatingSystem.IsLinux() && info.Environment.TryGetValue(MESA_DRIVER, out var driver) && driver == ZINK;
    internal static bool InheritsZink => Environment.GetEnvironmentVariable(MESA_DRIVER) == ZINK;

    internal void ConfigureRenderer(Game game, ProcessStartInfo info)
    {
        var renderer = Renderer(game);
        if (renderer == GameRenderer.Zink) info.Environment[MESA_DRIVER] = ZINK;
        if (renderer != GameRenderer.Vulkan) return;

        _CheckVulkan(game, info.FileName, launching: true);
        info.ArgumentList.Add(game.VulkanOption);
    }
    private const string EUROPE_RUN_DIRECTORY = "play-eu";
    private string _RunDirectory(Game game, int version)
    {
        if (game.WiiU) return Path.Combine(work, game.Id, WII_RUN_DIRECTORY);

        var european = CardProfile.Get(game.Id, version).European;
        return Path.Combine(work, game.Id, european ? EUROPE_RUN_DIRECTORY : CTR_RUN_DIRECTORY);
    }

    public string Preview(Game game, int version = WiiUContent.BASE_VERSION) => Path.Combine(_RunDirectory(game, version), TITLE_FILE);

    public GameFiles? Load(Game game)
    {
        try
        {
            if (!File.Exists(_Binding(game))) return null;

            var files = MobileHost.Active ? Import(game) : JsonSerializer.Deserialize<GameFiles>(File.ReadAllText(_Binding(game)));
            files?.Validate(game);
            return files;
        }
        catch (Exception) { return null; }
    }

    public GameFiles Import(Game game) => MobileHost.Imported(_CheckBuild(game).Directory, game);

    public void Bind(Game game, GameFiles files)
    {
        files.Validate(game);
        var reuseCardBuild = !game.WiiU && !MobileHost.Active && HasBuild(game, files.Version);
        if (reuseCardBuild)
        {
            using var image = File.OpenRead(files.Image);
            if (Convert.ToHexStringLower(SHA256.HashData(image)) != CardProfile.Get(game.Id, files.Version).Digest)
                throw new InvalidDataException("Image verification failed. Choose a supported decrypted 3DS image.");
        }

        var path = _Binding(game);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + TEMPORARY_EXTENSION, MobileHost.Ios ? IOS_IMPORT_MARKER : JsonSerializer.Serialize(files));
        File.Move(path + TEMPORARY_EXTENSION, path, true);
    }

    internal string BuildDirectory(Game game, int version = WiiUContent.BASE_VERSION)
    {
        if (LocalBuild.Portable) return PreparedDirectory(game, version);

        var dir = MobileHost.GameDirectory(work, game);
        return version == WiiUContent.BASE_VERSION || MobileHost.Active ? dir : dir + VERSION_SUFFIX + version;
    }

    internal string Scratch(Game game, Guid job) => LocalBuild.Scratch(game, job, work);

    internal string PreparedDirectory(Game game, int version)
    {
        var dir = Path.Combine(work, game.Id, game.WiiU ? LocalBuild.PPC_CACHE : LocalBuild.CACHE);
        return version == WiiUContent.BASE_VERSION ? dir : dir + VERSION_SUFFIX + version;
    }

    private (string Directory, string Executable) _BuildTarget(Game game, int version)
    {
        if (!LocalBuild.Portable)
        {
            var dir = BuildDirectory(game, version);
            var exe = _GameExecutable(dir, game.Assembly);
            if (!LocalBuild.CanPrepare(game) || _HasStandaloneCard(dir, exe)) return (dir, exe);
        }

        var cache = PreparedDirectory(game, version);
        return (cache, Path.Combine(cache, BINARY_DIRECTORY, game.Assembly + ASSEMBLY_EXTENSION));
    }

    private static bool _HasStandaloneCard(string dir, string exe) =>
        File.Exists(exe) && File.Exists(Path.ChangeExtension(exe, ASSEMBLY_EXTENSION)) && _HasCardFiles(dir);

    private static bool _HasCardFiles(string dir) =>
        File.Exists(Path.Combine(dir, CODE_FILE)) && File.Exists(Path.Combine(dir, HEADER_FILE));

    private static string _GameExecutable(string dir, string assembly)
    {
        var bin = Path.Combine(dir, GENERATED_DIRECTORY, BINARY_DIRECTORY, BUILD_TYPE, FRAMEWORK);
        if (MobileHost.Active) return Path.Combine(bin, assembly + ASSEMBLY_EXTENSION);

        if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS()) return Path.Combine(bin, assembly);

        var exe = Path.Combine(bin, assembly + EXE_EXTENSION);
        var ready = Path.Combine(dir, READY_DIRECTORY);
        var stamp = Path.Combine(ready, COMPLETION_FILE);
        if (!File.Exists(exe) || !File.Exists(stamp)) return exe;

        try
        {
            var source = new FileInfo(Path.Combine(bin, assembly + ASSEMBLY_EXTENSION));
            var compiled = new FileInfo(Path.Combine(ready, source.Name));
            if (File.ReadAllText(stamp).Trim() != string.Join(STAMP_SEPARATOR, source.LastWriteTimeUtc.Ticks, source.Length, compiled.Length))
                return exe;

            bool Matches(FileInfo file)
            {
                if (file.FullName == source.FullName || file.Extension == SYMBOLS_EXTENSION) return true;

                var copy = new FileInfo(Path.Combine(ready, Path.GetRelativePath(bin, file.FullName)));
                return copy.Exists && copy.Length == file.Length && copy.LastWriteTimeUtc == file.LastWriteTimeUtc;
            }

            if (!new DirectoryInfo(bin).EnumerateFiles(ALL_FILES, SearchOption.AllDirectories).All(Matches))
                return exe;

            return Path.Combine(ready, assembly + EXE_EXTENSION);
        }
        catch (IOException) { return exe; }
        catch (UnauthorizedAccessException) { return exe; }
    }

    internal static bool PortableAssembly(string path, string assembly)
    {
        const string part = "Boom.Part";
        try
        {
            using var input = File.OpenRead(path);
            using var pe = new PEReader(input);
            if (!pe.HasMetadata || pe.PEHeaders.CorHeader?.EntryPointTokenOrRelativeVirtualAddress is null or 0) return false;

            var reader = pe.GetMetadataReader();
            if (!reader.IsAssembly || !reader.StringComparer.Equals(reader.GetAssemblyDefinition().Name, assembly)) return false;

            return reader.AssemblyReferences.Select(handle => reader.GetString(reader.GetAssemblyReference(handle).Name))
                .Where(name => name.StartsWith(part, StringComparison.Ordinal))
                .All(name => Path.GetFileName(name) == name &&
                    new FileInfo(Path.Combine(Path.GetDirectoryName(path)!, name + ASSEMBLY_EXTENSION)) is { Exists: true, Length: > 0 });
        }
        catch (Exception ex) when (ex is BadImageFormatException or IOException or UnauthorizedAccessException) { return false; }
    }

    public bool HasBuild(Game game, int version = WiiUContent.BASE_VERSION)
    {
        try
        {
            var build = _CheckBuild(game, version);
            return File.Exists(Path.ChangeExtension(build.Executable, ASSEMBLY_EXTENSION));
        }
        catch (InvalidOperationException) { return false; }
    }

    public (string Assembly, string Rpx) TitleBuild(int version = WiiUContent.BASE_VERSION)
    {
        var game = Game.All.Single(g => g.WiiU);
        var (dir, exe) = _BuildTarget(game, version);
        var assembly = Path.ChangeExtension(exe, ASSEMBLY_EXTENSION);
        var rpx = Path.Combine(dir, CODE_DIRECTORY, RPX_FILE);
        if (!File.Exists(assembly) || !_HasProgram(rpx, version))
            throw new InvalidOperationException("Build Rise of Lyric locally to enable the animated title.");

        return (assembly, rpx);
    }

    private static bool _HasProgram(string path, int version)
    {
        if (!File.Exists(path)) return false;

        if (!LocalBuild.Portable && version == WiiUContent.BASE_VERSION) return true;

        try
        {
            using var program = File.OpenRead(path);
            return Convert.ToHexStringLower(SHA256.HashData(program)) == WiiUContent.ExpectedHash(version);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    internal string GameAssembly(Game game, int version) => _CheckBuild(game, version).Executable;

    private (string Directory, string Executable, string Rpx) _CheckBuild(Game game, int version = WiiUContent.BASE_VERSION)
    {
        var (dir, exe) = _BuildTarget(game, version);
        var rpx = Path.Combine(dir, CODE_DIRECTORY, RPX_FILE);
        if (!File.Exists(exe) || game.UsesHost(exe) && !PortableAssembly(exe, game.Assembly) ||
            !(game.WiiU ? _HasProgram(rpx, version) : _HasCardFiles(dir)))
            throw new InvalidOperationException(MobileHost.Active ? MobileHost.ImportMessage(game) : $"Missing local build for {game.Name}. See README.");

        return (dir, exe, rpx);
    }

    internal int? CrystalTier()
    {
        const string crystal = "sc";
        var card = Game.All.Single(title => title.Id == crystal);
        if (Load(card) is not { } files) return null;

        return CrystalProgress.Linked(_RunDirectory(card, files.Version));
    }

    public ProcessStartInfo Start(Game game, GameFiles files)
    {
        var (dir, exe, rpx) = _CheckBuild(game, files.Version);
        var run = _RunDirectory(game, files.Version);
        Directory.CreateDirectory(run);
        var info = new ProcessStartInfo(exe) { WorkingDirectory = run, UseShellExecute = false, CreateNoWindow = true };
        if (game.UsesHost(exe))
        {
            info.FileName = LocalBuild.Host;
            LocalBuild.AppendLauncher(info);
            info.ArgumentList.Add(LocalBuild.RUN);
            info.ArgumentList.Add(game.Id);
        }

        if (!MobileHost.Active) info.Environment[ControlMap.SETTING] = ControlPath(game);
        if (!MobileHost.Active) info.Environment[DisplayPair.SETTINGS] = _DisplaysPath(game);
        if (!MobileHost.Active) info.Environment[ModLibrary.SETTING] = Mods(game).Root;
        string[] args = game.WiiU
            ? [RPX_OPTION, rpx, WUX_OPTION, files.Image]
            : [dir, CCI_OPTION, files.Image];
        if (game.WiiU && !WiiUContent.IsUnpacked(files.Image))
            args = [.. args, DISC_OPTION, files.DiscKey!, COMMON_OPTION, files.CommonKey!];
        Array.ForEach(args, info.ArgumentList.Add);
        info.ArgumentList.Add(MENU_OPTION);
        info.ArgumentList.Add(ScreenLayout.LAYOUT_OPTION);
        info.ArgumentList.Add(Layout(game).ToString());
        Video(game).Append(info.ArgumentList);
        if (game.WiiU)
        {
            if (LuminousStyle) info.ArgumentList.Add(ModContent.LUMINOUS_STYLE);
            info.ArgumentList.Add(LyricProgress.OPTION);
            info.ArgumentList.Add(Path.GetFullPath(Path.Combine(work, SETTINGS_DIRECTORY, LyricProgress.SETTING)));
            Wiiu.CrystalLink.Append(info.ArgumentList, CrystalTier());
        }
        else
        {
            info.ArgumentList.Add(RESOLUTION_OPTION);
            info.ArgumentList.Add(Resolution(game).ToString());
        }

        ConfigureRenderer(game, info);
        info.ArgumentList.Add(PREVIEW_OPTION);
        info.ArgumentList.Add(LOG_OPTION);
        info.ArgumentList.Add(LOG_FILE);
        return info;
    }
}
