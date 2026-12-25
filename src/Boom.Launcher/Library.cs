using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Text.Json;
using Boom.Formats.Ctr;
using Boom.Formats.Wiiu;

namespace Boom.Launcher;

internal enum GameRenderer { Default, Vulkan, Zink }

internal sealed class Game(string id, string name, string assembly, ulong programId = 0)
{
    public string Id => id;
    public string Name => name;
    public string Assembly => assembly;
    public ulong ProgramId => programId;
    public bool WiiU => ProgramId == 0;
    private const string WII_RUNTIME = "Boom.Wiiu.Runtime.dll", CTR_RUNTIME = "Boom.Ctr.Runtime.dll";
    private const string WII_MODULE = "boom_gx2.dll", CTR_MODULE = "boom_vulkan.dll";
    private const string WII_OPTION = "--vulkan-wiiu", CTR_OPTION = "--vulkan-3ds";
    private const string WII_DYLIB = "libboom_gx2.dylib", CTR_DYLIB = "libboom_vulkan.dylib";
    internal string VulkanModule => OperatingSystem.IsMacOS()
        ? WiiU
            ? WII_DYLIB
            : CTR_DYLIB
        : WiiU
            ? WII_MODULE
            : CTR_MODULE;
    internal string VulkanOption => WiiU ? WII_OPTION : CTR_OPTION;

    internal bool RuntimeSupports(string exe, string typeName, string method)
    {
        var path = Path.Combine(Path.GetDirectoryName(exe)!, WiiU ? WII_RUNTIME : CTR_RUNTIME);
        if (!File.Exists(path)) return false;

        using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        var reader = pe.GetMetadataReader();
        return reader.TypeDefinitions.Select(reader.GetTypeDefinition)
            .Where(type => reader.StringComparer.Equals(type.Name, typeName))
            .Any(type => type.GetMethods().Any(m =>
                reader.StringComparer.Equals(reader.GetMethodDefinition(m).Name, method)));
    }

    public static readonly Game[] GAMES =
    [
        new("rol", "Rise of Lyric", "RiseOfLyric"),
        new("sc", "Shattered Crystal", "ShatteredCrystal", 0x0004000000127500),
        new("fi", "Fire & Ice", "FireAndIce", 0x0004000000161300),
    ];

    private static readonly ScreenMode[] MODES = Enum.GetValues<ScreenMode>();
    private static readonly ScreenMode[] COMBINED = MODES.Where(mode => !mode.Separate()).ToArray();
    public ScreenMode[] Layouts(GameRenderer renderer) =>
        MobileHost.Active || WiiU && renderer == GameRenderer.Vulkan ? COMBINED : MODES;

    public static Game[] All => GAMES;
    public static int[] Indices { get; } = Enumerable.Range(0, GAMES.Length).ToArray();
}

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
    private const string WII_RUN_DIRECTORY = "run", CTR_RUN_DIRECTORY = "play";
    private const string IOS_IMPORT_MARKER = "{}";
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
    private const string VULKAN_TYPE = "Vulkan", OPEN_METHOD = "Open";
    private const string INSTALL_NATIVE = "Vulkan files missing. Extract the full Windows preview or use OpenGL.";
    private const string INSTALL_MAC = "Run ./tools/build-macos.sh install to install the MoltenVK renderer.";
    private const string REBUILD_MAC = "Rebuild the game runtime for MoltenVK.";
    private const string REBUILD_NATIVE = "Rebuild the game runtime for Vulkan, or choose OpenGL.";
    internal const string SINGLE_WINDOW = "Wii U Vulkan needs one window. Use OpenGL for separate displays.";
    private const string MESA_DRIVER = "MESA_LOADER_DRIVER_OVERRIDE";
    private const int MIN_SCALE = 1, MAX_SCALE = 4, DEFAULT_SCALE = 3;

    private string _Binding(Game game) => Path.Combine(work, SETTINGS_DIRECTORY, game.Id + BINDING_EXTENSION);
    private string? _ReadSetting(Game game, string extension)
    {
        try { return File.ReadAllText(Path.Combine(work, SETTINGS_DIRECTORY, game.Id + extension)).Trim(); }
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
            var exe = _GameExecutable(Path.Combine(work, game.Id), game.Assembly);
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

        var bundle = WindowsVulkan.Bundle(appDirectory ?? AppContext.BaseDirectory, game);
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
    private void _SaveSetting(Game game, string extension, string value)
    {
        var path = Path.Combine(work, SETTINGS_DIRECTORY, game.Id + extension);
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
        var dir = MobileHost.GameDirectory(work, game);
        var assembly = Path.ChangeExtension(_GameExecutable(dir, game.Assembly), ASSEMBLY_EXTENSION);
        var rpx = Path.Combine(dir, CODE_DIRECTORY, RPX_FILE);
        if (!File.Exists(assembly) || !File.Exists(rpx))
            throw new InvalidOperationException("Build Rise of Lyric locally to enable the animated title.");

        return (assembly, rpx);
    }

    private (string Directory, string Executable, string Rpx) _CheckBuild(Game game)
    {
        var dir = MobileHost.GameDirectory(work, game);
        var exe = _GameExecutable(dir, game.Assembly);
        var rpx = Path.Combine(dir, CODE_DIRECTORY, RPX_FILE);
        if (!File.Exists(exe) || !(game.WiiU ? File.Exists(rpx) :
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
