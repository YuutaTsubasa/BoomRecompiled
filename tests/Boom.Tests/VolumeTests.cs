using System.Text;
using Boom.Formats.Wiiu;
using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class VolumeTests
{
    private const string GAME = "0005000010175b00", PATCH = "0005000e10175b00";
    private const string APP = "code/app.xml", META = "meta/meta.xml", RPX = "code/WiiULauncher.rpx";
    private const string SHARED = "content/Sonic_Crytek/first_load.wiiu.stream", BASE = "content/Sonic_Crytek/frontend.wiiu.stream";
    private const string ARCHIVE_ENTRY = "{0}_v{1}/{2}";
    private const string UPDATE = "update", ARCHIVE = "game.WUA";
    private const int VERSION = 16, ORIGINAL = 0, KEYLESS_ARGS = 4;
    private const int START = 0, ONE_BYTE = 1, FILE_SIZE = 2, BUFFER_SIZE = 4, EOF = 0;
    private const string INVALID_XML = "<!DOCTYPE app><app/>", MERGED = "merged", OTHER = "0005000010177800";
    private const string HOST = "test", ROOT = "/", NEW_FILE = "content/new";
    private const string TITLE_FIELD = "<title_id>{0}</title_id>", PRODUCT = "<product_code>WUP-P-BSSE</product_code>";
    private const string APP_XML = "<app>{0}<title_version>{1:X4}</title_version></app>";
    private const string META_XML = "<menu>{0}{1}<title_version>{2}</title_version></menu>";
    private static readonly Game TITLE = Game.All.Single(game => game.WiiU);

    internal static void Sources()
    {
        _DiscRegions();
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var dir = root.FullName;
            var archive = Path.Combine(dir, ARCHIVE);
            var patch = Path.Combine(dir, UPDATE);
            var library = new Library(dir);
            Equal(false, library.BuildDirectory(TITLE) == library.BuildDirectory(TITLE, VERSION));
            Equal(false, WiiUContent.ExpectedHash(ORIGINAL) == WiiUContent.ExpectedHash(VERSION));
            _Folder(dir, _Layer(GAME, ORIGINAL));
            _Check(dir, ORIGINAL);
            _Check(Path.Combine(dir, RPX), ORIGINAL);
            _Folder(patch, _Layer(PATCH, VERSION));
            _Check(dir, VERSION);
            _CheckMods(dir, library);
            Equal((byte)ORIGINAL, File.ReadAllBytes(Path.Combine(dir, SHARED))[0]);
            _Folder(patch, _Layer(GAME, ORIGINAL));
            _Reject(() => WiiUContent.Open(dir).Dispose());
            _Folder(patch, _Layer(PATCH, VERSION));
            File.WriteAllText(Path.Combine(patch, APP), INVALID_XML);
            _Reject(() => WiiUContent.Open(dir).Dispose());

            var merged = Path.Combine(dir, MERGED);
            _Folder(merged, _Layer(GAME, ORIGINAL));
            _Folder(merged, _Layer(GAME, VERSION));
            _Check(merged, VERSION);
            _Folder(merged, _Layer(OTHER, ORIGINAL));
            _Reject(() => WiiUContent.Open(merged).Dispose());

            var game = _Entries(GAME, ORIGINAL);
            WuaTests.Write(archive, game);
            _Check(archive, ORIGINAL);
            WuaTests.Write(archive, [.. game, .. _Entries(PATCH, VERSION)]);
            _Check(archive, VERSION);
            WuaTests.Write(archive, [.. game, .. _Entries(PATCH, VERSION + 1)]);
            _Reject(() => WiiUContent.Open(archive).Dispose());
            WuaTests.Write(archive, _Entries(PATCH, VERSION));
            _Reject(() => WiiUContent.Open(archive).Dispose());
        }
        finally { root.Delete(true); }
    }

    internal static void UpdateSelection()
    {
        const string separate = "separate", external = "patch", bad = "wrong-region";
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var dir = Path.Combine(root.FullName, separate);
            var patch = Path.Combine(root.FullName, external);
            var other = Path.Combine(root.FullName, bad);
            var archive = Path.Combine(root.FullName, ARCHIVE);
            _Folder(dir, _Layer(GAME, ORIGINAL));
            _Folder(patch, _Layer(PATCH, VERSION));
            _Folder(other, _Layer(OTHER, VERSION));
            var files = GameFiles.FromImage(TITLE, dir);
            Equal(null, files.ToggleUpdate(() => null));
            var candidate = files.ToggleUpdate(() => patch)!;
            Equal(patch, candidate.UpdateSource);
            Equal(null, files.UpdateSource);
            Equal(patch, LocalBuild.Command(dir, HOST, TITLE, candidate, Guid.Empty).Environment[WiiUContent.UPDATE_SETTING]);
            Equal(true, LocalBuild.CanPrepare(TITLE, VERSION));
            _CheckOverlay(dir, patch);
            _Reject(() => WiiUContent.Open(dir, update: other).Dispose());
            _Reject(() => WiiUContent.Open(dir, update: dir).Dispose());
            _Folder(Path.Combine(dir, UPDATE), _Layer(PATCH, VERSION));
            _CheckOriginal(dir);
            WuaTests.Write(archive, [.. _Entries(GAME, ORIGINAL), .. _Entries(PATCH, VERSION)]);
            _CheckOriginal(archive);
            _CheckOverlay(archive, patch);
            var merged = Path.Combine(root.FullName, MERGED);
            _Folder(merged, _Layer(GAME, ORIGINAL));
            _Folder(merged, _Layer(GAME, VERSION));
            _Reject(() => WiiUContent.Open(merged, update: WiiUContent.ORIGINAL).Dispose());
        }
        finally { root.Delete(true); }
    }

    private static void _CheckOriginal(string path)
    {
        var disabled = GameFiles.FromImage(TITLE, path).WithUpdate(null, useOriginal: true);
        Equal(WiiUContent.ORIGINAL, disabled.UpdateSource);
        using var source = WiiUContent.Open(path, update: disabled.UpdateSource);
        Equal(ORIGINAL, source.Version);
        Equal(false, source.Files.Any(file => file.Path == ROOT + NEW_FILE));
        var enabled = disabled.ToggleUpdate(() => null)!;
        Equal(null, enabled.UpdateSource);
        using var automatic = WiiUContent.Open(path, update: enabled.UpdateSource);
        Equal(VERSION, automatic.Version);
    }

    private static void _CheckOverlay(string path, string patch)
    {
        using var source = WiiUContent.Open(path, update: patch);
        Equal(VERSION, source.Version);
        var bytes = new byte[BUFFER_SIZE];
        int Read(string name) => source.ReadAt(source.Files.Single(file => file.Path == ROOT + name), START, bytes);
        Equal(ONE_BYTE, Read(BASE));
        Equal((byte)ONE_BYTE, bytes[START]);
        Equal(FILE_SIZE, Read(SHARED));
        Equal((byte)VERSION, bytes[START]);
        Equal(ONE_BYTE, Read(NEW_FILE));
    }

    private static void _DiscRegions()
    {
        const string us = "WUP-P-BSSE-00", eu = "WUP-P-BSSP-00", jp = "WUP-P-BSSJ-00", unknown = "WUP-P-TEST-00";
        WiiUContent.ValidateProduct(us);
        Throws<InvalidDataException>(() => WiiUContent.ValidateProduct(unknown));
        Throws<InvalidDataException>(() => WiiUContent.ValidateProduct(eu));
        Throws<InvalidDataException>(() => WiiUContent.ValidateProduct(jp));
    }

    private static void _CheckMods(string dir, Library library)
    {
        const string pack = "Test", manifest = "mod.json", extra = "content/extra";
        const string info = """{"game":"rol","name":"Test"}""";
        const int size = 3;
        var mods = library.Mods(TITLE);
        var folder = Path.Combine(mods.Root, pack);
        _Folder(folder, [(SHARED, [ONE_BYTE, ONE_BYTE, ORIGINAL]), (RPX, [ORIGINAL]), (extra, [ORIGINAL])]);
        File.WriteAllText(Path.Combine(folder, manifest), info);
        mods.Toggle(pack);
        var replaced = new List<string>();
        using (var source = ModContent.Mount(WiiUContent.Open(dir), mods, replaced.Add))
        {
            Equal(true, source is ModContent { ReplacesFirstLoad: true });
            Equal(ROOT + SHARED, replaced.Single());
            Equal(VERSION, source.Version);
            Equal(false, source.Files.Any(f => f.Path == ROOT + extra));
            var file = source.Files.Single(f => f.Path == ROOT + SHARED);
            Equal((long)size, file.Size);
            var buffer = new byte[BUFFER_SIZE];
            Equal(FILE_SIZE, source.ReadAt(file, ONE_BYTE, buffer));
            Equal((byte)ORIGINAL, buffer[ONE_BYTE]);
            Equal(EOF, source.ReadAt(file, size, buffer));
            Equal(ONE_BYTE, source.ReadAt(source.Executable, START, buffer));
            Equal((byte)VERSION, buffer[START]);
        }

        mods.Toggle(pack);
        using var restored = ModContent.Mount(WiiUContent.Open(dir), mods, replaced.Add);
        Equal(false, restored is ModContent { ReplacesFirstLoad: true });
        Equal(ROOT + SHARED, replaced.Single());
        Equal((long)FILE_SIZE, restored.Files.Single(f => f.Path == ROOT + SHARED).Size);
        _Check(dir, VERSION);
    }

    private static void _Check(string selected, int version)
    {
        var files = GameFiles.FromImage(TITLE, selected);
        Equal(null, files.DiscKey);
        Equal(null, files.CommonKey);
        var command = LocalBuild.Command(files.Image, HOST, TITLE, files, Guid.Empty);
        Equal(KEYLESS_ARGS, command.ArgumentList.Count);
        Equal(files.Image, command.ArgumentList[^1]);
        using var source = WiiUContent.Open(files.Image);
        Equal(version, source.Version);
        var file = source.Files.Single(f => f.Path == ROOT + SHARED);
        var buffer = new byte[BUFFER_SIZE];
        Equal(FILE_SIZE, source.ReadAt(file, START, buffer));
        Equal((byte)version, buffer[0]);
        Equal(ONE_BYTE, source.ReadAt(file, ONE_BYTE, buffer));
        Equal((byte)ONE_BYTE, buffer[0]);
        Equal(EOF, source.ReadAt(file, FILE_SIZE, buffer));
        Equal(true, source.Files.Any(f => f.Path == ROOT + BASE));
        Equal(ONE_BYTE, source.ReadAt(source.Executable, START, buffer));
        Equal((byte)version, buffer[0]);
        _Reject(() => files.Validate(TITLE));
    }

    private static void _Reject(Action action)
    {
        var rejected = false;
        try { action(); }
        catch (InvalidDataException) { rejected = true; }

        Equal(true, rejected);
    }

    private static (string Path, byte[] Data)[] _Entries(string id, int version) =>
        _Layer(id, version).Select(f => (string.Format(ARCHIVE_ENTRY, id, version, f.Path), f.Data)).ToArray();

    private static (string Path, byte[] Data)[] _Layer(string id, int version)
    {
        var title = string.Format(TITLE_FIELD, id);
        var app = string.Format(APP_XML, title, version);
        var meta = string.Format(META_XML, title, PRODUCT, version);
        return [(APP, Encoding.UTF8.GetBytes(app)), (META, Encoding.UTF8.GetBytes(meta)),
            (RPX, [(byte)version]), (SHARED, [(byte)version, ONE_BYTE]), (version == ORIGINAL ? BASE : NEW_FILE, [ONE_BYTE])];
    }

    private static void _Folder(string dir, (string Path, byte[] Data)[] files) =>
        Array.ForEach(files, file =>
        {
            var path = Path.Combine(dir, file.Path);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, file.Data);
        });
}
