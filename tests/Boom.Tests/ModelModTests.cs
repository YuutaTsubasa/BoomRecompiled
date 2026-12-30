using System.IO.Compression;
using Boom.Formats;
using Boom.Formats.Wiiu;
using static Boom.Tests.Check;
using static Boom.Tests.StreamFixture;

namespace Boom.Tests;

internal static class ModelModTests
{
    private const string GAME = "rol", CRYSTAL = "sc", MODEL = "objects/sample.chr", MATERIAL = "objects/sample.mtl";
    private const string TEXTURE = "objects/detail.dds", ANIMATION = "animations/sample.dba", PROP = "objects/prop.cgf";
    private const string LEVEL = "/content/Sonic_Crytek/Levels/sample.wiiu.stream", PACK = "model.wiiu.stream";
    private const string ZIP = "alternative.zip", ZIPPED = "example/alternate.wiiu.stream";
    private const string MANIFEST = "mod.json", INFO = """{"game":"rol","name":"Loose"}""";
    private const string OVERRIDES = "content/StreamOverrides/", NORMAL = "0/", SUIT = "-1/";
    private const string BASE = "original", CUSTOM = "longer replacement", SECOND = "alt", ADDED = "new texture";
    private const string TRAVERSAL = "objects/../sample.chr", UNSUPPORTED = "code/demo.rpx", WRONG_MAGIC = "test";
    private const int UP = -1, EMPTY = 0, LAST_BYTE = 1;
    private const int FIRST_CHECKSUM = 12;
    private const uint EXTRA_CHECKSUM = 0xec077571;
    private const byte INVALID_TOKEN = 0xff;
    private const short COMMON = -1, ALTERNATE = 1;
    private static readonly Entry ORIGINAL = new(MODEL, BASE), MODIFIED = new(MODEL, CUSTOM, Compressed: true);
    private static readonly Entry PAINT = new(MATERIAL, CUSTOM, COMMON), EXTRA = new(TEXTURE, ADDED, COMMON);
    private static readonly Entry ALT = new(MATERIAL, SECOND, ALTERNATE), DEFAULT = new(MATERIAL, BASE, COMMON);
    private static readonly Entry OTHER = new(PROP, BASE), MOTION = new(ANIMATION, BASE);

    internal static void ModelPackOverrides()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var mods = new ModLibrary(Path.Combine(temp.FullName, GAME), GAME);
            var source = Path.Combine(temp.FullName, PACK);
            File.WriteAllBytes(source, Pack(MODIFIED, PAINT, EXTRA, new(ANIMATION, SECOND)));
            var id = Boom.Launcher.LyricMusicMod.Install(mods, source);
            var level = Pack(ORIGINAL, DEFAULT, ALT, MOTION, OTHER);
            Equal(false, mods.List().Single().Enabled);
            Equal(true, level.SequenceEqual(_Read(mods, level)));
            mods.Toggle(id);
            var active = mods.Resolve();
            Equal(CUSTOM, File.ReadAllText(active[OVERRIDES + NORMAL + MODEL]));
            Equal(ADDED, File.ReadAllText(active[OVERRIDES + SUIT + TEXTURE]));
            var patched = _Read(mods, level);
            Equal(EXTRA_CHECKSUM, System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(patched.AsSpan(FIRST_CHECKSUM)));
            CheckEntries(patched, MODIFIED, PAINT, ALT, EXTRA, new(ANIMATION, SECOND), OTHER);
            var unrelated = Pack(OTHER, ALT);
            Equal(true, unrelated.SequenceEqual(_Read(mods, unrelated)));
            mods.Toggle(id);
            Equal(true, level.SequenceEqual(_Read(mods, level)));
        }
        finally { temp.Delete(true); }
    }

    internal static void ModelPackPriority()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var mods = new ModLibrary(Path.Combine(temp.FullName, GAME), GAME);
            var folder = Directory.CreateDirectory(Path.Combine(mods.Root, GAME));
            File.WriteAllText(Path.Combine(folder.FullName, MANIFEST), INFO);
            var path = Path.Combine(folder.FullName, OVERRIDES, NORMAL, PROP);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, CUSTOM);
            mods.Toggle(folder.Name);
            var level = Pack(OTHER, MOTION);
            var loose = new Entry(PROP, CUSTOM);
            CheckEntries(_Read(mods, level), loose, MOTION);

            var zip = Path.Combine(temp.FullName, ZIP);
            var replacement = new Entry(PROP, SECOND);
            using (var archive = new ZipArchive(File.Create(zip), ZipArchiveMode.Create))
            using (var output = archive.CreateEntry(ZIPPED).Open())
                output.Write(Pack(replacement, MODIFIED with { Name = MODEL.ToUpperInvariant() }));

            var second = mods.Install(zip);
            mods.Toggle(second);
            Equal(folder.Name, mods.List().First().SharedFiles.Single().Winner!.Id);
            var combined = Pack(OTHER, MOTION, ORIGINAL);
            CheckEntries(_Read(mods, combined), loose, MOTION, MODIFIED);
            mods.Move(second, UP);
            CheckEntries(_Read(mods, combined), replacement, MOTION, MODIFIED);
            mods.Toggle(second);
            CheckEntries(_Read(mods, combined), loose, MOTION, ORIGINAL);
        }
        finally { temp.Delete(true); }
    }

    internal static void InvalidModelPacks()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var mods = new ModLibrary(Path.Combine(temp.FullName, GAME), GAME);
            var source = Path.Combine(temp.FullName, PACK);
            File.WriteAllBytes(source, Pack(ORIGINAL));
            var handheld = new ModLibrary(Path.Combine(temp.FullName, CRYSTAL), CRYSTAL);
            Throws<InvalidDataException>(() => handheld.Install(source));

            void Reject(byte[] bytes)
            {
                File.WriteAllBytes(source, bytes);
                Throws<InvalidDataException>(() => mods.Install(source));
                Equal(EMPTY, mods.List().Count);
            }

            Reject(System.Text.Encoding.UTF8.GetBytes(WRONG_MAGIC));
            Reject(Pack());
            Reject(Pack(ORIGINAL, EXTRA)[..^LAST_BYTE]);
            var damaged = Pack(MODIFIED);
            damaged[^(CUSTOM.Length + LAST_BYTE)] = INVALID_TOKEN;
            Reject(damaged);
            Reject(Pack(ORIGINAL, new(TRAVERSAL, CUSTOM)));
            Reject(Pack(ORIGINAL, new(UNSUPPORTED, CUSTOM)));
            Reject(Pack(ORIGINAL, MODIFIED with { Name = MODEL.ToUpperInvariant() }));
        }
        finally { temp.Delete(true); }
    }

    private static byte[] _Read(ModLibrary mods, byte[] data)
    {
        var errors = new List<string>();
        using var content = ModContent.Mount(new StreamFixture(LEVEL, data), mods, _ => { }, errors.Add);
        var result = ReadAndCheckRanges(content);
        Equal(EMPTY, errors.Count, errors.FirstOrDefault());
        return result;
    }
}
