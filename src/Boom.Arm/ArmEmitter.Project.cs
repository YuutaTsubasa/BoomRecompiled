using System.Text;
using static System.String;

namespace Boom.Arm;

public sealed partial class ArmEmitter
{
    private const string PROJECT_FILE = "Boom.Generated.csproj";
    private const string ENTRY_FILE = "Program.cs";
    private const string CHUNK_FILE = "Functions_{0:D3}.cs";
    private const string TABLE_FILE = "Table.cs";
    private const string PROJECT = """
            <Project Sdk="Microsoft.NET.Sdk">
              <!-- Generated from game code. Do not commit. -->
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>net11.0</TargetFramework>
                <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
                <Nullable>disable</Nullable>
                <RunAnalyzers>false</RunAnalyzers>
                <ImplicitUsings>disable</ImplicitUsings>
                <AssemblyName>{0}</AssemblyName>
                <DebugType>none</DebugType>
                <NoWarn>CS0164;CS0162;CS1591</NoWarn>
              </PropertyGroup>
              <ItemGroup>
                <ProjectReference Include="{1}" />
              </ItemGroup>
            </Project>
            """;
    private const string ENTRY = """
            // Generated. Do not commit.
            unsafe
            {
                var dir = args.Length > 0 ? args[0] : ".";
                return Boom.Ctr.Runtime.Run(System.IO.File.ReadAllBytes(System.IO.Path.Combine(dir, "code.bin")),
                    System.IO.File.ReadAllBytes(System.IO.Path.Combine(dir, "exheader.bin")),
                    Boom.Generated.Code.Addresses, Boom.Generated.Code.Entries());
            }
            """;
    private const int DEFAULT_CHUNK_SIZE = 2000;
    private const int FIRST_CHUNK = 0;
    private const int CHUNK_STEP = 1;
    private const long INITIAL_BYTES = 0;
    private const string CHUNK_HEADER = "// Generated from game code. Do not commit.\n#pragma warning disable CS0164, CS0162\nusing Boom.Ctr;\nnamespace Boom.Generated;\n\npublic static partial class Code\n{\n";
    private const string CHUNK_END = "}\n";
    private const string TABLE_HEADER = "// Generated from game code. Do not commit.\nnamespace Boom.Generated;\n\npublic static unsafe partial class Code\n{\n    public static readonly uint[] Addresses = [\n";
    private const string ADDRESS = "        0x{0:X}u,\n";
    private const string ENTRIES_HEADER = "    ];\n\n    public static delegate*<Boom.Ctr.Cpu, void>[] Entries() => [\n";
    private const string FUNCTION = "        &{0},\n";
    private const string TABLE_END = "    ];\n}\n";

    public static void EmitProject(string dir, string runtimeProject, string assemblyName)
    {
        File.WriteAllText(Path.Combine(dir, PROJECT_FILE), Format(PROJECT, assemblyName, runtimeProject));
        File.WriteAllText(Path.Combine(dir, ENTRY_FILE), ENTRY);
    }

    public (long Bytes, int Files) EmitAll(string dir, int perFile = DEFAULT_CHUNK_SIZE)
    {
        Directory.CreateDirectory(dir);
        var functions = discovery.Functions.Where(discovery.Insns.ContainsKey).ToList();
        var chunks = (functions.Count + perFile - 1) / perFile;
        long total = INITIAL_BYTES;
        string ChunkPath(int index) => Path.Combine(dir, Format(CHUNK_FILE, index));
        Enumerable.InfiniteSequence(chunks, CHUNK_STEP).Select(ChunkPath).TakeWhile(File.Exists).ToList().ForEach(File.Delete);
        Parallel.For(FIRST_CHUNK, chunks, chunk =>
        {
            var sb = new StringBuilder(CHUNK_HEADER);
            functions.Skip(chunk * perFile).Take(perFile)
                .Aggregate(sb, (builder, f) => builder.Append(EmitFunction(f)).Append(NEW_LINE));
            sb.Append(CHUNK_END);
            File.WriteAllText(ChunkPath(chunk), sb.ToString());
            Interlocked.Add(ref total, sb.Length);
        });

        var table = new StringBuilder(TABLE_HEADER);
        functions.ForEach(f => table.AppendFormat(ADDRESS, f));
        table.Append(ENTRIES_HEADER);
        functions.ForEach(f => table.AppendFormat(FUNCTION, Name(f)));
        table.Append(TABLE_END);
        File.WriteAllText(Path.Combine(dir, TABLE_FILE), table.ToString());
        return (total + table.Length, chunks + 1);
    }
}
