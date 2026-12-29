using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Boom.Formats.Wiiu;

internal sealed class MaterialOverride
{
    internal const string PREFIX = "content/MaterialOverrides/";
    private const string EXTENSION = ".mtl", MATERIAL = "Material", PATCH = "MaterialPatch", NAME = "Name";
    private const string INVALID = "Invalid material override. Check the .mtl format and size.";
    private const int MAX_BYTES = 1024 * 1024, START = 0, CHANNELS = 3, SCALAR = 1;
    private const string EMISSIVE = "Emissive", DIFFUSE = "Diffuse", SPECULAR = "Specular";
    private const string OPACITY = "Opacity", SHININESS = "Shininess", GLOW = "GlowAmount";
    private const char COMMA = ',';
    private readonly XElement _definition;

    private readonly byte[]? _replacement;

    private MaterialOverride(XElement definition, byte[]? replacement = null)
    {
        _definition = definition;
        _replacement = replacement;
    }

    internal static Dictionary<string, MaterialOverride> WithLuminousStyle(Dictionary<string, MaterialOverride> materials)
    {
        const string path = "objects/characters/1_heroes/{0}/{0}.mtl";
        var result = new Dictionary<string, MaterialOverride>(materials, materials.Comparer);
        Array.ForEach(PALETTE, color =>
        {
            var patch = new XElement(PATCH, new XAttribute(NAME, color.Body), new XAttribute(EMISSIVE, color.Light),
                new XAttribute(DIFFUSE, color.Base), new XAttribute(GLOW, color.Glow));
            result.TryAdd(string.Format(path, color.Hero), new MaterialOverride(patch));
        });
        return result;
    }

    private static readonly (string Hero, string Body, string Light, string Base, string Glow)[] PALETTE =
    [
        ("sonic", "SonicBody_M1", "0.02,0.65,1", "0.22,0.78,1", "2.2"),
        ("tails", "Body_M", "1,0.55,0.04", "1,0.69,0.16", "1.35"),
        ("knuckles", "KnucklesBody_M", "1,0.18,0.015", "1,0.38,0.15", "1.6"),
        ("amy", "Amy_Body_M", "1,0.11,0.53", "1,0.35,0.66", "2.5")
    ];

    internal static Dictionary<string, MaterialOverride> Collect(IReadOnlyDictionary<string, string> files)
    {
        const int totalLimit = 16 * MAX_BYTES;
        var entries = files.Where(pair => pair.Key.StartsWith(PREFIX, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (entries.Sum(pair => new FileInfo(pair.Value).Length) > totalLimit) throw new InvalidDataException(INVALID);

        return entries.ToDictionary(pair => pair.Key[PREFIX.Length..], pair => _Load(pair.Key, pair.Value),
            StringComparer.OrdinalIgnoreCase);
    }

    private static MaterialOverride _Load(string target, string file)
    {
        if (!target.EndsWith(EXTENSION, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(INVALID);

        using var input = File.OpenRead(file);
        if (input.Length is <= START or > MAX_BYTES) throw new InvalidDataException(INVALID);

        try
        {
            using var reader = XmlReader.Create(input, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MAX_BYTES
            });
            var root = XElement.Load(reader);
            if (root.Name == MATERIAL) return _Full(root);

            if (root.Name != PATCH || root.HasElements || !string.IsNullOrWhiteSpace(root.Value) || string.IsNullOrWhiteSpace(root.Attribute(NAME)?.Value))
                throw new InvalidDataException(INVALID);

            var changes = root.Attributes().Where(a => a.Name != NAME).ToList();
            if (changes.Count == START) throw new InvalidDataException(INVALID);

            changes.ForEach(_Validate);
            return new MaterialOverride(root);
        }
        catch (XmlException ex) { throw new InvalidDataException(INVALID, ex); }
    }

    private static MaterialOverride _Full(XElement root)
    {
        if (root.DescendantsAndSelf().Any(node => node.Name.Namespace != XNamespace.None ||
            node.Attributes().Any(a => a.IsNamespaceDeclaration || a.Name.Namespace != XNamespace.None)))
            throw new InvalidDataException(INVALID);

        return new MaterialOverride(root, CryXml.Encode(root));
    }

    private static void _Validate(XAttribute attribute)
    {
        const int maxParameter = 128;
        if (attribute.Value.Length > maxParameter) throw new InvalidDataException(INVALID);

        var count = attribute.Name.ToString() switch
        {
            EMISSIVE or DIFFUSE or SPECULAR => CHANNELS,
            OPACITY or SHININESS or GLOW => SCALAR,
            _ => throw new InvalidDataException(INVALID)
        };
        var values = attribute.Value.Split(COMMA);
        if (values.Length != count || values.Any(value =>
            !float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || !float.IsFinite(number)))
            throw new InvalidDataException(INVALID);
    }

    internal byte[]? Apply(CryEntry entry)
    {
        if (_replacement != null) return _replacement;

        if (entry.Size is <= START or > MAX_BYTES) throw new InvalidDataException(INVALID);

        var original = CryXml.Xml(entry.Decode());
        var name = _definition.Attribute(NAME)!.Value;
        var targets = original.DescendantsAndSelf(MATERIAL).Where(node => node.Attribute(NAME)?.Value == name).ToList();
        if (targets.Count == START) return null;

        targets.ForEach(node => _definition.Attributes().Where(a => a.Name != NAME).ToList()
            .ForEach(attribute => node.SetAttributeValue(attribute.Name, attribute.Value)));
        return CryXml.Encode(original);
    }
}
