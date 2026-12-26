using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Text.Json;
using Boom.Formats.Ctr;
using Boom.Formats.Wiiu;

namespace Boom.Launcher;

internal sealed class GameFiles(string image, string? discKey = null, string? commonKey = null) : Titles.ITitleSource
{
    private const string DISC_EXTENSION = ".disckey", COMMON_FILE = "wiiu-common.key";
    private const int MAIN_PARTITION = 0;
    private const string LYRIC_PRODUCT = "WUP-P-BSSE-";
    private const int KEY_BYTES = 16;
    private const string DISC_LABEL = "disc key", COMMON_LABEL = "Wii U common key";
    private const string LAUNCHER_PATH = "/code/WiiULauncher.rpx";

    private static readonly byte[] ROM_FS_MAGIC = "IVFC"u8.ToArray();
    public string Image { get; } = image;
    public string? DiscKey { get; } = discKey;
    public string? CommonKey { get; } = commonKey;

    public static GameFiles FromImage(Game game, string path)
    {
        path = Path.GetFullPath(path);
        if (!game.WiiU) return new(path);

        var disc = Path.ChangeExtension(path, DISC_EXTENSION);
        var common = Path.Combine(Path.GetDirectoryName(path)!, COMMON_FILE);
        return new(path, File.Exists(disc) ? disc : null, File.Exists(common) ? common : null);
    }

    public void Validate(Game game)
    {
        if (!File.Exists(Image)) throw new InvalidDataException("Image missing. Choose your ROM again.");

        if (game.WiiU) _ValidateDisc();
        else _ValidateCard(game);
    }

    private void _ValidateCard(Game game)
    {
        var length = new FileInfo(Image).Length;
        using var card = new Ncsd(Image);
        var (offset, size) = card.Partitions[0];
        if (size == 0 || offset + size > length) throw new InvalidDataException("Incomplete 3DS image.");

        var app = card.OpenPartition(MAIN_PARTITION);
        if (app.ProgramId != game.ProgramId) throw new InvalidDataException($"Choose the US version of {game.Name}.");

        if (!app.NoCrypto) throw new InvalidDataException("Choose a decrypted .cci or .3ds image.");

        if (app.RomFsSize == 0 || app.RomFsOffset + app.RomFsSize > size)
            throw new InvalidDataException("Incomplete 3DS RomFS.");

        using var stream = File.OpenRead(Image);
        stream.Position = offset + app.RomFsOffset;
        Span<byte> magic = stackalloc byte[ROM_FS_MAGIC.Length];
        stream.ReadExactly(magic);
        if (!magic.SequenceEqual(ROM_FS_MAGIC)) throw new InvalidDataException("Invalid 3DS RomFS.");
    }

    private void _ValidateDisc()
    {
        using var image = new WuxImage(Image);
        if (!image.ReadProductCode().StartsWith(LYRIC_PRODUCT, StringComparison.Ordinal))
            throw new InvalidDataException("Choose the US Rise of Lyric WUX.");

        static byte[] Key(string? file, string name)
        {
            if (!File.Exists(file) || new FileInfo(file).Length != KEY_BYTES)
                throw new InvalidDataException($"Choose a 16-byte {name}.");

            return File.ReadAllBytes(file);
        }

        var disc = new WudDisc(image, Key(DiscKey, DISC_LABEL));
        var (fst, _) = disc.OpenGame(Key(CommonKey, COMMON_LABEL));
        if (!fst.Files.Any(f => f.Path.Equals(LAUNCHER_PATH, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Missing Wii U game executable.");
    }
}

internal sealed class Library(string work, string? appDirectory = null)
{
    private const string SETTINGS_DIRECTORY = "launcher", TEMPORARY_EXTENSION = ".tmp";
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
    private const string RENDERER_EXTENSION = ".renderer", ZINK = "zink", DEFAULT_DRIVER = "default", NATIVE = "vulkan", VULKAN_TYPE = "Vulkan", OPEN_METHOD = "Open";
    private const string INSTALL_NATIVE = "Vulkan files missing. Extract the full Windows preview or use OpenGL.";
    private const string MAC_BUNDLE = "Vulkan", MOLTEN = "libMoltenVK.dylib", GLSLANG = "libglslang.dylib";
    private const string EXTRACT_MAC = "Vulkan files missing. Extract the complete Mac preview into a new folder.";
    private const string INSTALL_MAC = "Run ./tools/build-macos.sh install to install the MoltenVK renderer.";
    private const string REBUILD_MAC = "Rebuild the game runtime for MoltenVK.";
    private const string REBUILD_NATIVE = "Rebuild the game runtime for Vulkan, or choose OpenGL.";
    internal const string SINGLE_WINDOW = "Wii U Vulkan needs one window. Use OpenGL for separate displays.";
    private const string MESA_DRIVER = "MESA_LOADER_DRIVER_OVERRIDE";
    private const int MIN_SCALE = 1, MAX_SCALE = 4, DEFAULT_SCALE = 3;

    internal string ControlPath(Game? game) =>
        Path.GetFullPath(Path.Combine(work, SETTINGS_DIRECTORY, (game?.Id ?? SETTINGS_DIRECTORY) + ControlMap.EXTENSION));
    private string _Binding(Game game) => Path.Combine(work, SETTINGS_DIRECTORY, game.Id + BINDING_EXTENSION);
    private const string PROMPT_SETTING = "prompts";
    internal PromptStyle Prompts => Enum.TryParse<PromptStyle>(_ReadSetting(PROMPT_SETTING), out var style)
        && Enum.IsDefined(style) ? style : PromptStyle.Auto;
    internal void SavePrompts(PromptStyle value) => _SaveSetting(PROMPT_SETTING, value.ToString());

    private const string WINDOW_SETTING = "fullscreen";
    internal bool Fullscreen => bool.TryParse(_ReadSetting(WINDOW_SETTING), out var enabled) && enabled;
    internal void SaveFullscreen(bool enabled) => _SaveSetting(WINDOW_SETTING, enabled.ToString());

    private string? _ReadSetting(Game game, string extension) => _ReadSetting(game.Id + extension);
    private string? _ReadSetting(string name)
    {
        try { return File.ReadAllText(Path.Combine(work, SETTINGS_DIRECTORY, name)).Trim(); }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private string _DisplaysPath(Game game) => Path.GetFullPath(Path.Combine(work, SETTINGS_DIRECTORY, game.Id + DisplayPair.EXTENSION));
    public DisplayPair Displays(Game game) => DisplayPair.Load(_DisplaysPath(game));
    public void SaveDisplays(Game game, DisplayPair pair) => pair.Save(_DisplaysPath(game));

    public ScreenMode Layout(Game game)
    {
        var mode = ScreenLayout.Parse(_ReadSetting(game, LAYOUT_EXTENSION));
        return mode.Separate() && (MobileHost.Active || RequiresVulkan && game.WiiU) ? ScreenMode.Single : mode;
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

    internal static ScreenMode NextLayout(Game game, GameRenderer renderer, ScreenMode current, int delta)
    {
        var modes = game.Layouts(renderer);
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
            var exe = _GameExecutable(BuildDirectory(game), game.Assembly);
            _CheckVulkan(game, exe, Layout(game), launching: false);
        }

        _SaveSetting(game, RENDERER_EXTENSION, renderer switch
        {
            GameRenderer.Vulkan => NATIVE,
            GameRenderer.Zink => ZINK,
            _ => DEFAULT_DRIVER
        });
    }

    private void _CheckVulkan(Game game, string exe, ScreenMode layout, bool launching)
    {
        if (MobileHost.Active) return;

        if (game.WiiU && layout.Separate()) throw new InvalidOperationException(SINGLE_WINDOW);

        var app = appDirectory ?? AppContext.BaseDirectory;
        if (LocalBuild.Available && RequiresVulkan)
        {
            var dir = Path.Combine(app, MAC_BUNDLE);
            string[] modules = [game.VulkanModule, MOLTEN, GLSLANG];
            if (!modules.All(name => File.Exists(Path.Combine(dir, name)))) throw new InvalidOperationException(EXTRACT_MAC);

            return;
        }

        var bundle = WindowsVulkan.Bundle(app, game);
        if (LocalBuild.Available)
        {
            if (bundle == null) throw new InvalidOperationException(INSTALL_NATIVE);

            return;
        }

        _CheckExternalRuntime(game, exe, launching, bundle);
    }

    private static void _CheckExternalRuntime(Game game, string exe, bool launching, string? bundle)
    {
        if (bundle != null && !launching && !File.Exists(exe)) return;

        var bin = Path.GetDirectoryName(exe)!;
        var installed = RequiresVulkan ? File.Exists(Path.Combine(bin, game.VulkanModule)) : WindowsVulkan.Installed(bin, game);
        if (bundle == null && !installed) throw new InvalidOperationException(RequiresVulkan ? INSTALL_MAC : INSTALL_NATIVE);

        var rebuild = RequiresVulkan ? REBUILD_MAC : REBUILD_NATIVE;

        try
        {
            if (!game.RuntimeSupports(exe, VULKAN_TYPE, OPEN_METHOD)) throw new InvalidOperationException(rebuild);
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

        _CheckVulkan(game, info.FileName, Layout(game), launching: true);
        info.ArgumentList.Add(game.VulkanOption);
    }
    private void _SaveSetting(Game game, string extension, string value) => _SaveSetting(game.Id + extension, value);
    private void _SaveSetting(string name, string value)
    {
        var path = Path.Combine(work, SETTINGS_DIRECTORY, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + TEMPORARY_EXTENSION, value);
        File.Move(path + TEMPORARY_EXTENSION, path, true);
    }
    private string _RunDirectory(Game game) => Path.Combine(work, game.Id, game.WiiU ? WII_RUN_DIRECTORY : CTR_RUN_DIRECTORY);
    public string Preview(Game game) => Path.Combine(_RunDirectory(game), TITLE_FILE);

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
        var path = _Binding(game);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + TEMPORARY_EXTENSION, MobileHost.Ios ? IOS_IMPORT_MARKER : JsonSerializer.Serialize(files));
        File.Move(path + TEMPORARY_EXTENSION, path, true);
    }

    internal string BuildDirectory(Game game) => LocalBuild.Available
        ? Path.Combine(work, game.Id, game.WiiU ? LocalBuild.PPC_CACHE : LocalBuild.CACHE)
        : MobileHost.GameDirectory(work, game);

    private static string _GameExecutable(string dir, string assembly)
    {
        if (LocalBuild.Available) return Path.Combine(dir, BINARY_DIRECTORY, assembly + ASSEMBLY_EXTENSION);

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

    public bool HasBuild(Game game)
    {
        try
        {
            var build = _CheckBuild(game);
            return File.Exists(Path.ChangeExtension(build.Executable, ASSEMBLY_EXTENSION));
        }
        catch (InvalidOperationException) { return false; }
    }

    public (string Assembly, string Rpx) TitleBuild()
    {
        var game = Game.All.Single(g => g.WiiU);
        var dir = BuildDirectory(game);
        var assembly = Path.ChangeExtension(_GameExecutable(dir, game.Assembly), ASSEMBLY_EXTENSION);
        var rpx = Path.Combine(dir, CODE_DIRECTORY, RPX_FILE);
        if (!File.Exists(assembly) || !File.Exists(rpx))
            throw new InvalidOperationException("Build Rise of Lyric locally to enable the animated title.");

        return (assembly, rpx);
    }

    internal string GameAssembly(Game game) => _CheckBuild(game).Executable;

    private (string Directory, string Executable, string Rpx) _CheckBuild(Game game)
    {
        var dir = BuildDirectory(game);
        var exe = _GameExecutable(dir, game.Assembly);
        var rpx = Path.Combine(dir, CODE_DIRECTORY, RPX_FILE);
        if (!File.Exists(exe) || LocalBuild.Available && !PortableAssembly(exe, game.Assembly) || !(game.WiiU ? File.Exists(rpx) :
            File.Exists(Path.Combine(dir, CODE_FILE)) && File.Exists(Path.Combine(dir, HEADER_FILE))))
            throw new InvalidOperationException(MobileHost.Active ? MobileHost.ImportMessage(game) : $"Missing local build for {game.Name}. See README.");

        return (dir, exe, rpx);
    }

    public ProcessStartInfo Start(Game game, GameFiles files)
    {
        var (dir, exe, rpx) = _CheckBuild(game);
        var run = _RunDirectory(game);
        Directory.CreateDirectory(run);
        var info = new ProcessStartInfo(exe) { WorkingDirectory = run, UseShellExecute = false, CreateNoWindow = true };
        if (LocalBuild.Available)
        {
            info.FileName = LocalBuild.Host;
            info.ArgumentList.Add(LocalBuild.RUN);
            info.ArgumentList.Add(game.Id);
        }

        if (!MobileHost.Active) info.Environment[ControlMap.SETTING] = ControlPath(game);
        if (!MobileHost.Active) info.Environment[DisplayPair.SETTINGS] = _DisplaysPath(game);
        string[] args = game.WiiU
            ? [RPX_OPTION, rpx, WUX_OPTION, files.Image, DISC_OPTION, files.DiscKey!, COMMON_OPTION, files.CommonKey!]
            : [dir, CCI_OPTION, files.Image];
        Array.ForEach(args, info.ArgumentList.Add);
        info.ArgumentList.Add(MENU_OPTION);
        info.ArgumentList.Add(ScreenLayout.LAYOUT_OPTION);
        info.ArgumentList.Add(Layout(game).ToString());
        if (!game.WiiU)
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
