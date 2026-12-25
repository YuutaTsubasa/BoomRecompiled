using System.Xml.Linq;

namespace Boom.Ppc;

public sealed partial class PpcEmitter
{
    private const int CHUNKS_PER_PROJECT = 8;
    private const string INSTALL_HEADER = "    public static unsafe void Install(delegate*<Boom.Wiiu.Cpu, void>[] e) {\n";
    private const string INSTALL_CALL = "        F{0:D3}.Install(e);\n";
    private const string PART_NAME = "Boom.Part{0:D3}";
    private const string PROPERTIES = "PropertyGroup", ITEMS = "ItemGroup", NAME = "AssemblyName";
    private const string OUTPUT = "OutputType", LIBRARY = "Library", SUFFIX = ".csproj";
    private const string INCLUDE = "Include", REFERENCE = "ProjectReference", COMPILE = "Compile";
    private const string DEFAULT_ITEMS = "EnableDefaultCompileItems", PARENT = "..";

    private string _EmitParts(string dir, string project)
    {
        var template = XElement.Parse(project);
        template.Element(PROPERTIES)!.SetElementValue(DEFAULT_ITEMS, false);
        var main = new XElement(template);
        var items = main.Element(ITEMS)!;
        items.Add(_Include(COMPILE, ENTRY_FILE), _Include(COMPILE, TABLE_FILE));
        var chunks = Enumerable.Range(FIRST_CHUNK, _CountChunks(DEFAULT_CHUNK_SIZE));
        Array.ForEach(chunks.Chunk(CHUNKS_PER_PROJECT).ToArray(), part =>
        {
            var name = string.Format(PART_NAME, part[FIRST_CHUNK] / CHUNKS_PER_PROJECT);
            var output = new XElement(template);
            var properties = output.Element(PROPERTIES)!;
            properties.SetElementValue(OUTPUT, LIBRARY);
            properties.SetElementValue(NAME, name);
            output.Element(ITEMS)!.Add(part.Select(i => _Include(COMPILE, Path.Combine(PARENT, string.Format(CHUNK_FILE, i)))));
            Directory.CreateDirectory(Path.Combine(dir, name));
            var relative = Path.Combine(name, name + SUFFIX);
            output.Save(Path.Combine(dir, relative));
            items.Add(_Include(REFERENCE, relative));
        });
        return main.ToString();
    }

    private static XElement _Include(string type, string path) => new(type, new XAttribute(INCLUDE, path));
}
