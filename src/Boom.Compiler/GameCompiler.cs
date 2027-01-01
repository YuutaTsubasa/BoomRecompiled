using System.Reflection;
using System.Reflection.Metadata;
using System.Text;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace Boom.Compiler;

public static class GameCompiler
{
    private const string PART_PATTERN = "Boom.Part*";
    private const string PROJECT_SUFFIX = ".csproj", DLL_SUFFIX = ".dll";
    private const string COMPILE = "Compile", INCLUDE = "Include";
    private const string ENTRY = "Program.cs", TABLE = "Table.cs", FUNCTIONS = "Functions_*.cs";
    private const string FRAMEWORK = "System.Runtime";
    private const string NO_METADATA = "Cannot read assembly metadata for {0}.";
    private const string ERROR = "{0} in {1} at line {2}";
    private const int ERROR_LIMIT = 5;

    public static void Compile(string sourceDir, string outputDir, string assemblyName,
        Action<int, int>? progress = null, bool mobile = false, CancellationToken cancellation = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(assemblyName);
        if (assemblyName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ArgumentException(nameof(assemblyName));

        Directory.CreateDirectory(outputDir);
        var parts = Directory.GetDirectories(sourceDir, PART_PATTERN).Order(StringComparer.Ordinal).ToArray();
        var runtime = parts.Length == 0 ? typeof(Ctr.Runtime) : typeof(Wiiu.Runtime);
        using var core = _Metadata(typeof(object).Assembly);
        using var framework = _Metadata(Assembly.Load(FRAMEWORK));
        using var game = _Metadata(runtime.Assembly);
        MetadataReference[] references = [core.GetReference(), framework.GetReference(), game.GetReference()];
        var libraries = new List<AssemblyMetadata>();
        var resources = new List<ResourceDescription>();
        try
        {
            Array.ForEach(parts, part =>
            {
                progress?.Invoke(libraries.Count + resources.Count + 1, parts.Length);
                var name = Path.GetFileName(part) + DLL_SUFFIX;
                var path = Path.Combine(mobile ? part : outputDir, name);
                _Emit(path, OutputKind.DynamicallyLinkedLibrary, _PartFiles(sourceDir, part), references, cancellation);
                if (mobile) resources.Add(new ResourceDescription(name, () => File.OpenRead(path), isPublic: false));
                else libraries.Add(AssemblyMetadata.CreateFromFile(path));
                GC.Collect();
            });

            string[] main = [Path.Combine(sourceDir, ENTRY), Path.Combine(sourceDir, TABLE)];
            var files = parts.Length == 0 ? main.Concat(Directory.GetFiles(sourceDir, FUNCTIONS).Order(StringComparer.Ordinal)) : main;
            _Emit(Path.Combine(outputDir, assemblyName + DLL_SUFFIX), OutputKind.ConsoleApplication, files,
                references.Concat(libraries.Select(library => library.GetReference())), cancellation, resources);
        }
        finally
        {
            libraries.ForEach(library => library.Dispose());
        }
    }

    private static unsafe AssemblyMetadata _Metadata(Assembly assembly)
    {
        if (OperatingSystem.IsIOS() && File.Exists(assembly.Location))
            return AssemblyMetadata.CreateFromFile(assembly.Location);

        if (!assembly.TryGetRawMetadata(out var bytes, out var length))
            throw new InvalidOperationException(string.Format(NO_METADATA, assembly.GetName().Name));

        return AssemblyMetadata.Create(ModuleMetadata.CreateFromMetadata((nint)bytes, length));
    }

    private static IEnumerable<string> _PartFiles(string sourceDir, string part)
    {
        var project = XElement.Load(Path.Combine(part, Path.GetFileName(part) + PROJECT_SUFFIX));
        return project.Descendants(COMPILE).Select(item =>
        {
            var name = Path.GetFileName((string?)item.Attribute(INCLUDE));
            if (name == null || !System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(FUNCTIONS, name))
                throw new InvalidDataException(COMPILE);

            return Path.Combine(sourceDir, name);
        });
    }

    private static SyntaxTree _Parse(string path, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        using var stream = File.OpenRead(path);
        return CSharpSyntaxTree.ParseText(SourceText.From(stream, Encoding.UTF8), path: Path.GetFileName(path),
            cancellationToken: cancellation);
    }

    private static void _Emit(string path, OutputKind kind, IEnumerable<string> files,
        IEnumerable<MetadataReference> references, CancellationToken cancellation, IEnumerable<ResourceDescription>? resources = null)
    {
        var options = new CSharpCompilationOptions(kind, optimizationLevel: OptimizationLevel.Release,
            allowUnsafe: true, deterministic: true);
        var trees = files.Select(file => _Parse(file, cancellation));
        var compilation = CSharpCompilation.Create(Path.GetFileNameWithoutExtension(path), trees, references, options);
        Microsoft.CodeAnalysis.Emit.EmitResult result;
        using (var output = File.Open(path, FileMode.CreateNew, FileAccess.Write))
            result = compilation.Emit(output, manifestResources: resources, cancellationToken: cancellation);

        if (!result.Success)
        {
            File.Delete(path);
            var errors = result.Diagnostics.Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
            throw new InvalidDataException(string.Join(Environment.NewLine, errors.Take(ERROR_LIMIT).Select(_Describe)));
        }
    }

    private static string _Describe(Diagnostic diagnostic)
    {
        var span = diagnostic.Location.GetLineSpan();
        return string.Format(ERROR, diagnostic.Id, span.Path, span.StartLinePosition.Line + 1);
    }
}
