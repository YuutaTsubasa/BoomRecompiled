using System.Text;
using Boom.Formats.Wiiu;
using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class SuitTests
{
    private sealed class GameMetadata(byte[] data) : WiiUContent
    {
        private const int START = 0;
        private const string PATH = "/meta/meta.xml";
        public override IReadOnlyList<FstFile> Files { get; } = [new(PATH, START, data.Length, START, START)];
        public override int ReadAt(FstFile file, long position, Span<byte> destination)
        {
            data.CopyTo(destination);
            return data.Length;
        }

        public override void Dispose() { }
    }

    private const string DLC = "dlc", CODE = "code", BAD = "not an add-on", APP = "app.xml";

    internal static void MissingAddOn()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            Equal(false, LyricAddOn.Available(temp.FullName));
            var code = Directory.CreateDirectory(Path.Combine(temp.FullName, DLC, CODE));
            File.WriteAllText(Path.Combine(code.FullName, APP), BAD);
            Equal(false, LyricAddOn.Available(temp.FullName));
        }
        finally { temp.Delete(true); }
    }

    private const string META = "meta", META_FILE = "meta.xml", CONTENT = "content", TEST_FILE = "sample.txt";
    private const string TICKET = "title.tik", ARCHIVE = "test.wua", PREFIX = "/0005000c10175b00_v0/";
    private const string XML = "<app><title_id>0005000c10175b00</title_id><title_version>0000</title_version><group_id>1</group_id></app>";
    private const string INFO = "<menu><title_id>0005000c10175b00</title_id><title_version>0</title_version></menu>";

    private static void _CheckGame(string path, string id, AddOnStatus expected)
    {
        const string xml = "<menu><title_id>{0}</title_id></menu>";
        using var game = new GameMetadata(Encoding.UTF8.GetBytes(string.Format(xml, id)));
        using var addOn = LyricAddOn.OpenForGame(path, game, out var status);
        Equal(expected, status);
        Equal(null, addOn);
    }

    internal static void AddOnDetection()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var root = temp.FullName;
            _Unavailable(root, AddOnStatus.NotFound);
            var folder = Path.Combine(root, DLC);
            var code = Directory.CreateDirectory(Path.Combine(folder, CODE)).FullName;
            File.WriteAllText(Path.Combine(code, APP), XML);
            var meta = Directory.CreateDirectory(Path.Combine(folder, META)).FullName;
            File.WriteAllText(Path.Combine(meta, META_FILE), INFO);
            _Unavailable(root, AddOnStatus.InvalidContent);
            var content = Directory.CreateDirectory(Path.Combine(folder, CONTENT)).FullName;
            File.WriteAllText(Path.Combine(content, TEST_FILE), TEST_FILE);
            _Unavailable(root, AddOnStatus.MissingTicket);
            const string game = "0005000010175b00", update = "0005000e10175b00", other = "0005000010177800";
            _CheckGame(root, game, AddOnStatus.MissingTicket);
            _CheckGame(root, update, AddOnStatus.MissingTicket);
            _CheckGame(root, other, AddOnStatus.WrongGame);
            Equal(AddOnStatus.MissingTicket, LyricAddOn.Inspect(folder + Path.DirectorySeparatorChar));
            const string us = "10175b00", eu = "10177800";
            File.WriteAllText(Path.Combine(code, APP), XML.Replace(us, eu));
            Equal(AddOnStatus.WrongGame, LyricAddOn.Inspect(folder));
            File.WriteAllText(Path.Combine(code, APP), XML);
            var external = Path.Combine(root, TICKET);
            File.WriteAllText(external, BAD);
            Equal(AddOnStatus.InvalidTicket, LyricAddOn.Inspect(folder, external));
            _FolderSetting(root, folder, external);
            const string cos = "cos.xml", valid = "<app/>";
            File.WriteAllText(Path.Combine(code, cos), BAD);
            _Unavailable(root, AddOnStatus.InvalidContent);
            File.WriteAllText(Path.Combine(code, cos), valid);
            File.WriteAllText(Path.Combine(code, TICKET), BAD);
            _Unavailable(root, AddOnStatus.InvalidTicket);
            File.WriteAllText(Path.Combine(meta, META_FILE), BAD);
            _Unavailable(root, AddOnStatus.InvalidContent);
            _CheckArchive(Path.Combine(root, ARCHIVE));
        }
        finally { temp.Delete(true); }
    }

    private static void _Unavailable(string path, AddOnStatus expected)
    {
        using var result = LyricAddOn.OpenLocal(path, out var status);
        Equal(expected, status);
        Equal(null, result);
        Equal(false, LyricAddOn.Available(path));
    }

    private static void _CheckArchive(string path)
    {
        const string baseFile = "/base/content/sample.txt", app = "code/app.xml", meta = "meta/meta.xml", content = "content/sample.txt";
        var sample = Encoding.UTF8.GetBytes(TEST_FILE);
        WuaTests.Write(path, (baseFile, sample));
        Equal(AddOnStatus.NotFound, LyricAddOn.Inspect(path));
        WuaTests.Write(path, (PREFIX + app, Encoding.UTF8.GetBytes(XML)), (PREFIX + meta, Encoding.UTF8.GetBytes(INFO)),
            (PREFIX + content, sample));
        Equal(AddOnStatus.MissingTicket, LyricAddOn.Inspect(path));
        const string newer = "/0005000c10175b00_v1/";
        WuaTests.Write(path, (newer + app, Encoding.UTF8.GetBytes(XML)), (PREFIX + meta, Encoding.UTF8.GetBytes(INFO)),
            (PREFIX + content, sample));
        Equal(AddOnStatus.InvalidContent, LyricAddOn.Inspect(path));
        WuaTests.Write(path, (newer + app, Encoding.UTF8.GetBytes(XML)), (newer + meta, Encoding.UTF8.GetBytes(INFO)),
            (newer + content, sample));
        Equal(AddOnStatus.InvalidContent, LyricAddOn.Inspect(path));
        const string first = "0000</title_version>", next = "0001</title_version>";
        const string zero = ">0</title_version>", one = ">1</title_version>";
        WuaTests.Write(path, (PREFIX + app, sample), (newer + app, Encoding.UTF8.GetBytes(XML.Replace(first, next))),
            (newer + meta, Encoding.UTF8.GetBytes(INFO.Replace(zero, one))), (newer + content, sample));
        Equal(AddOnStatus.MissingTicket, LyricAddOn.Inspect(path));
        File.Delete(path);
    }

    private static void _FolderSetting(string root, string folder, string ticket)
    {
        const int first = 0;
        var library = new Library(root);
        var page = new ExtraPages(first, null, null, null, library);
        Equal(AddOnStatus.MissingTicket, page.SetAddOn(folder, null));
        Equal(AddOnStatus.InvalidTicket, page.SetAddOn(folder, ticket));
        Equal(false, page.AddOn);
        Equal(null, library.AddOn.Folder);
        library.SaveAddOn(folder, ticket);
        var linked = new ExtraPages(first, null, null, null, library);
        Equal(true, linked.AddOn);
        Equal(ticket, library.AddOn.Ticket);
        linked.SetAddOn(null, null);
        Equal(null, library.AddOn.Folder);
        Equal(null, library.AddOn.Ticket);
        Equal(true, File.Exists(ticket));
    }

    internal static void LegacyPreference(string root, Library library, Game game, GameFiles files)
    {
        if (!game.WiiU) return;

        const string folder = "launcher", legacy = "rol.luminous-suits";
        var settings = Directory.CreateDirectory(Path.Combine(root, folder));
        File.WriteAllText(Path.Combine(settings.FullName, legacy), bool.TrueString);
        var original = library.Start(game, files).ArgumentList;
        Equal(false, original.Contains(LyricAddOn.OPTION));
        Equal(false, original.Contains(ModContent.LUMINOUS_STYLE));
        const string style = "rol.luminous-style", external = "external DLC";
        File.WriteAllText(Path.Combine(settings.FullName, style), bool.TrueString);
        library.SaveAddOn(external, TICKET);
        var linked = library.Start(game, files);
        Equal(false, linked.ArgumentList.Contains(ModContent.LUMINOUS_STYLE));
        Equal(external, linked.Environment[LyricAddOn.FOLDER_SETTING]);
        Equal(TICKET, linked.Environment[LyricAddOn.TICKET_SETTING]);
        library.SaveAddOn(null, null);
        Equal(null, library.Start(game, files).Environment[LyricAddOn.FOLDER_SETTING]);
    }
}
