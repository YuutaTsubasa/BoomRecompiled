using System.IO.Compression;
using System.Text;
using Boom.Formats;
using Boom.Formats.Wiiu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class MaterialTests
{
    private const int START = 0, BYTE_COUNT = 1;
    private const short COMMON = -1, ALTERNATE = 1;
    private const string GAME = "rol", MANIFEST = "mod.json", ZIP = "materials.zip";
    private const string INFO = """{"game":"rol","name":"Sample"}""";
    private const string TARGET = "/content/sample.wiiu.stream", ROOT = "content/MaterialOverrides/";
    private const string PATCH = """<MaterialPatch Name="Cloth" GlowAmount="2"/>""";
    private const string FULL = """<Material Name="New"/>""", INVALID = """<MaterialPatch Name="Cloth" Opacity="NaN"/>""";
    private const string ENTITY = "<!DOCTYPE Material><Material/>";
    private const string SUIT = "sample/suit.mtl", TRIM = "sample/trim.mtl", EXTRA = "other.bin";
    private const string CLOTH = "pbxml\0\0\u0001Material\0Name\0Cloth\0\0";
    private const string CHANGED = "pbxml\0\0\u0002Material\0Name\0Cloth\0GlowAmount\02\0\0";
    private const string NEW = "pbxml\0\0\u0001Material\0Name\0New\0\0";

    internal static void Overrides()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var library = new ModLibrary(Path.Combine(temp.FullName, GAME), GAME);
            var zip = Path.Combine(temp.FullName, ZIP);
            _Package(zip, ENTITY);
            Throws<InvalidDataException>(() => library.Install(zip));
            _Package(zip, INVALID);
            Throws<InvalidDataException>(() => library.Install(zip));
            _Package(zip, PATCH);
            var id = library.Install(zip);
            var original = _Stream(false);
            _Check(library, original, original, START);
            library.Toggle(id);
            const int matches = 2;
            _Check(library, original, _Stream(true), matches);
            var truncated = original[..^BYTE_COUNT];
            _Check(library, truncated, truncated, START, skipped: true);
            library.Toggle(id);
            _Check(library, original, original, START);
        }
        finally { temp.Delete(true); }
    }

    private const string HERO = "objects/characters/1_heroes/sonic/sonic.mtl";
    private const string BODY = "pbxml\0\0\u0001Material\0Name\0SonicBody_M1\0\0";
    private const string GLOW = "pbxml\0\0\u0004Material\0Name\0SonicBody_M1\0Emissive\00.02,0.65,1\0Diffuse\00.22,0.78,1\0GlowAmount\02.2\0\0";

    internal static void LuminousStyle()
    {
        const int match = 1;
        var original = _Stream(false, BODY);
        _Check(null, original, original, START);
        _Check(null, original, _Stream(false, GLOW), match, luminous: true);
        var other = _Stream(false, CLOTH);
        _Check(null, other, other, START, luminous: true);
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var library = new ModLibrary(Path.Combine(temp.FullName, GAME), GAME);
            var zip = Path.Combine(temp.FullName, ZIP);
            _Package(zip, FULL, HERO);
            var id = library.Install(zip);
            library.Toggle(id);
            _Check(library, original, _Stream(false, NEW), match, luminous: true);
            library.Toggle(id);
            _Check(library, original, _Stream(false, GLOW), match, luminous: true);
            _Check(library, original, original, START);
            _WholeStream(library, original);
        }
        finally { temp.Delete(true); }
    }

    private static void _WholeStream(ModLibrary library, byte[] original)
    {
        const string pack = "WholeStream", folder = "content", file = "sample.wiiu.stream";
        const int whole = 1;
        var root = Path.Combine(library.Root, pack);
        Directory.CreateDirectory(Path.Combine(root, folder));
        File.WriteAllText(Path.Combine(root, MANIFEST), INFO);
        File.WriteAllBytes(Path.Combine(root, folder, file), original);
        library.Toggle(pack);
        _Check(library, _Stream(false, CLOTH), original, whole, luminous: true);
    }

    private static void _Package(string path, string patch, string target = SUIT)
    {
        using var file = File.Create(path);
        using var zip = new ZipArchive(file, ZipArchiveMode.Create);
        void Add(string name, string text)
        {
            using var entry = zip.CreateEntry(name).Open();
            entry.Write(Encoding.UTF8.GetBytes(text));
        }

        Add(MANIFEST, INFO);
        Add(ROOT + target, patch);
        Add(ROOT + TRIM, FULL);
    }

    private static byte[] _Stream(bool modified, string? hero = null) => hero != null
        ? StreamFixture.Pack(new StreamFixture.Entry(HERO, hero, COMMON))
        : StreamFixture.Pack(new(SUIT, modified ? CHANGED : CLOTH, COMMON, !modified),
            new(SUIT, CLOTH, ALTERNATE), new(SUIT, NEW), new(TRIM, modified ? NEW : CLOTH), new(EXTRA, EXTRA));

    private static void _Check(ModLibrary? mods, byte[] original, byte[] expected, int matches, bool skipped = false, bool luminous = false)
    {
        var log = new List<string>();
        var errors = new List<string>();
        using var content = ModContent.Mount(new StreamFixture(TARGET, original), mods, log.Add, errors.Add, luminous);
        Equal(false, content is ModContent { ReplacesFirstLoad: true });
        Equal(true, expected.SequenceEqual(StreamFixture.ReadAndCheckRanges(content)));
        Equal(matches, log.Count);
        Equal(skipped, errors.Any());
    }
}
