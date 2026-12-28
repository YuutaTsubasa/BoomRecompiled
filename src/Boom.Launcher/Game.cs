using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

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

    private const string MANAGED_EXTENSION = ".dll";
    internal bool UsesHost(string exe) => LocalBuild.Portable ||
        LocalBuild.CanPrepare(this) && (exe == LocalBuild.Host || Path.GetExtension(exe) == MANAGED_EXTENSION);

    internal bool RuntimeSupports(string exe, string typeName, string method)
    {
        if (UsesHost(exe)) return true;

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
    public static ScreenMode[] Layouts => MobileHost.Active ? COMBINED : MODES;

    public static Game[] All => GAMES;
    public static int[] Indices { get; } = Enumerable.Range(0, GAMES.Length).ToArray();
}
