using System.Text;
using static System.String;

namespace Boom.Ppc;

public sealed partial class PpcEmitter
{
    private const string PROJECT_FILE = "Boom.Generated.csproj";
    private const string ENTRY_FILE = "Program.cs";
    private const string USINGS_FILE = "Usings.cs";
    private const string TABLE_FILE = "Table.cs";
    private const string CHUNK_FILE = "Functions_{0:D3}.cs";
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
                <AssemblyName>RiseOfLyric</AssemblyName>
                <RootNamespace>Boom.Generated</RootNamespace>
                <DebugType>none</DebugType>
                <GenerateDocumentationFile>false</GenerateDocumentationFile>
                <NoWarn>CS0164;CS0162;CS1591;CS8981</NoWarn>
                <ServerGarbageCollection>false</ServerGarbageCollection>
                <TieredPGO>false</TieredPGO>
              </PropertyGroup>
              <ItemGroup>
                <ProjectReference Include="{0}" />
              </ItemGroup>
            </Project>
            """;
    private const string ENTRY = """
            // Generated. Do not commit.
            using Boom.Wiiu;

            unsafe
            {
                string Arg(string name, string fallback)
                {
                    var i = System.Array.IndexOf(args, name);
                    return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
                }
                var options = new RuntimeOptions
                {
                    RpxPath = Arg("--rpx", "code/WiiULauncher.rpx"),
                    WuxPath = Arg("--wux", null!),
                    DiscKeyPath = Arg("--disc-key", null!),
                    CommonKeyPath = Arg("--common-key", null!),
                    TraceImports = System.Array.IndexOf(args, "--trace-imports") >= 0,
                    LogPath = Arg("--log", null!),
                    ShaderDumpDir = Arg("--dump-shaders", null!),
                };
                return Runtime.Run(options, Boom.Generated.Code.Addresses, Boom.Generated.Code.Entries(), Boom.Generated.Code.ImportNames);
            }
            """;
    private const int DEFAULT_CHUNK_SIZE = 4000;
    private const int ENTRIES_PER_PART = 20000;
    private const int FIRST_CHUNK = 0;
    private const long INITIAL_BYTES = 0;
    private const string USINGS_HEADER = "// Generated. Do not commit.\n";
    private const string CHUNK_IMPORT = "global using static Boom.Generated.F{0:D3};\n";
    private const string CHUNK_HEADER = "// Generated from game code. Do not commit.\n#pragma warning disable CS0164, CS0162\nusing Boom.Wiiu;\nnamespace Boom.Generated;\n\n";
    private const string CHUNK_CLASS = "public static class F{0:D3}\n{{\n";
    private const string CHUNK_END = "}\n";
    private const string TABLE_HEADER = "// Generated from game code. Do not commit.\nnamespace Boom.Generated;\n\npublic static unsafe partial class Code\n{\n";
    private const string ADDRESSES = "    public static readonly uint[] Addresses = [\n";
    private const string ADDRESS = "        0x{0:X}u,\n";
    private const string ARRAY_END = "    ];\n\n";
    private const string ENTRIES_HEADER = "    public static delegate*<Boom.Wiiu.Cpu, void>[] Entries() {{\n        var e = new delegate*<Boom.Wiiu.Cpu, void>[{0}];\n";
    private const string FILL_CALL = "        Fill{0}(e);\n";
    private const string ENTRIES_END = "        return e;\n    }\n";
    private const string FILL_HEADER = "    private static void Fill{0}(delegate*<Boom.Wiiu.Cpu, void>[] e) {{\n";
    private const string FILL_SLOT = "        e[{0}] = &{1};\n";
    private const string IMPORTS_HEADER = "\n    public static readonly string[] ImportNames = [\n";
    private const string IMPORT_NAME = "        \"{0}\",\n";
    private const string TABLE_ENDING = "    ];\n}\n";

    public void EmitProject(string dir, string runtimeProject)
    {
        var project = Format(PROJECT, System.Security.SecurityElement.Escape(runtimeProject));
        if (_slots != null) project = _EmitParts(dir, project);
        File.WriteAllText(Path.Combine(dir, PROJECT_FILE), project);
        File.WriteAllText(Path.Combine(dir, ENTRY_FILE), ENTRY);
    }

    public (long Bytes, int Files) EmitAll(string dir, int functionsPerFile = DEFAULT_CHUNK_SIZE)
    {
        if (_slots != null && functionsPerFile != DEFAULT_CHUNK_SIZE)
            throw new ArgumentOutOfRangeException(nameof(functionsPerFile));

        Directory.CreateDirectory(dir);
        var chunks = _CountChunks(functionsPerFile);
        var imports = Enumerable.Range(0, chunks).Select(c => Format(CHUNK_IMPORT, c));
        File.WriteAllText(Path.Combine(dir, USINGS_FILE), USINGS_HEADER + string.Concat(imports));
        long total = INITIAL_BYTES;
        Parallel.For(FIRST_CHUNK, chunks, chunk =>
        {
            var text = _Chunk(chunk, functionsPerFile);
            File.WriteAllText(Path.Combine(dir, Format(CHUNK_FILE, chunk)), text);
            Interlocked.Add(ref total, text.Length);
        });

        var table = _Table();
        File.WriteAllText(Path.Combine(dir, TABLE_FILE), table);
        return (total + table.Length, chunks + 1);
    }

    private int _CountChunks(int size) => (program.Functions.Count + size - 1) / size;

    private IEnumerable<int> _Indices(int part, int size)
    {
        var first = part * size;
        return Enumerable.Range(first, Math.Min(size, program.Functions.Count - first));
    }

    private string _Chunk(int chunk, int size)
    {
        var sb = new StringBuilder(CHUNK_HEADER).AppendFormat(CHUNK_CLASS, chunk);
        _Indices(chunk, size).Aggregate(sb, (builder, i) =>
            builder.Append(EmitFunction(program.Functions[i])).Append(NEW_LINE));
        if (_slots != null)
        {
            sb.Append(INSTALL_HEADER);
            _Indices(chunk, size).Aggregate(sb, (builder, i) =>
                builder.AppendFormat(FILL_SLOT, i, Name(program.Functions[i].Start)));
            sb.Append(FUNCTION_END);
        }

        sb.Append(CHUNK_END);
        if (mobile && chunk % CHUNKS_PER_PROJECT == FIRST_CHUNK) _AppendInstaller(sb, chunk);

        return sb.ToString();
    }

    private StringBuilder _AppendPart(StringBuilder table, int part)
    {
        table.AppendFormat(FILL_HEADER, part);
        _Indices(part, ENTRIES_PER_PART).Aggregate(table, (builder, i) =>
            builder.AppendFormat(FILL_SLOT, i, Name(program.Functions[i].Start)));
        return table.Append(FUNCTION_END);
    }

    private string _Table()
    {
        var table = new StringBuilder(TABLE_HEADER).Append(ADDRESSES);
        program.Functions.Aggregate(table, (builder, f) => builder.AppendFormat(ADDRESS, f.Start));
        table.Append(ARRAY_END).AppendFormat(ENTRIES_HEADER, program.Functions.Count);

        var parts = Enumerable.Range(0, _CountChunks(_slots == null ? ENTRIES_PER_PART : DEFAULT_CHUNK_SIZE));
        if (mobile) _AppendEmbeddedParts(table);
        else parts.Aggregate(table, (builder, p) => builder.AppendFormat(_slots == null ? FILL_CALL : INSTALL_CALL, p));
        table.Append(ENTRIES_END);
        if (mobile) table.Append(MOBILE_LOADER);
        if (_slots == null) parts.Aggregate(table, _AppendPart);
        table.Append(IMPORTS_HEADER);
        _importIds.OrderBy(k => k.Value)
            .Aggregate(table, (builder, pair) => builder.AppendFormat(IMPORT_NAME, pair.Key));
        return table.Append(TABLE_ENDING).ToString();
    }
}
