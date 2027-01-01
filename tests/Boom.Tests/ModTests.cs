using System.IO.Compression;
using Boom.Formats;
using Boom.Launcher;
using SharpCompress.Writers.SevenZip;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class ModTests
{
    private const string LYRIC = "rol", CRYSTAL = "sc", ZIP = "test.zip", MANIFEST = "mod.json";
    private const string STREAM = "first_load.wiiu.stream", TARGET = "content/Sonic_Crytek/" + STREAM;
    private const string WRAPPER = "Sample/", DATA = "sample", OTHER = "other";
    private const string INFO = """{"game":"rol","name":"Sample","version":"1.0","author":"Test"}""";
    private const int UP = -1, NONE = 0, SHARED_FILE = 1;
    private const string ESCAPE = "escape", TRAVERSAL = "content/../../escape", CODE = "code/game.rpx";
    private const string DRIVE = "content/C:/other", DUPLICATE = "content/sonic_crytek/" + STREAM;
    private const string WRONG = """{"game":"fi","name":"Wrong"}""";

    internal static void Packages()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            _MatchingNames(temp.FullName);
            var root = Path.Combine(temp.FullName, LYRIC);
            var zip = Path.Combine(temp.FullName, ZIP);
            var mods = new ModLibrary(root, LYRIC);
            _Invalid(mods, zip);
            _Zip(zip, (STREAM, DATA));
            var first = mods.Install(zip);
            Equal(false, mods.List().Single().Enabled);
            Equal(NONE, mods.Resolve().Count);
            mods.Toggle(first);
            Equal(DATA, File.ReadAllText(mods.Resolve()[TARGET]));
            _Reject(new ModLibrary(Path.Combine(temp.FullName, CRYSTAL), CRYSTAL), zip);

            _Zip(zip, (WRAPPER + MANIFEST, INFO), (WRAPPER + TARGET, OTHER));
            var second = mods.Install(zip);
            _Reject(mods, zip);
            mods.Toggle(second);
            Equal(true, mods.List().All(entry => entry.Conflicts == SHARED_FILE));
            Equal(DATA, File.ReadAllText(mods.Resolve()[TARGET]));
            mods.Move(second, UP);
            mods = new ModLibrary(root, LYRIC);
            Equal(second, mods.List().First().Id);
            Equal(OTHER, File.ReadAllText(mods.Resolve()[TARGET]));
            mods.Remove(second);
            Equal(DATA, File.ReadAllText(mods.Resolve()[TARGET]));
            Equal(second, mods.Install(zip));
            Equal(false, mods.List().Single(entry => entry.Id == second).Enabled);
            mods.Toggle(first);
            Equal(NONE, mods.Resolve().Count);
        }
        finally { temp.Delete(true); }
    }

    internal static void VoiceDub()
    {
        const string root = "content/Sonic_Crytek/", cue = root + "French/vo_global.acb";
        const string bank = root + "French/vo_global.awb", effort = root + "Spanish/exertions/hero.acb";
        const string intro = root + "Movies/Intro.bk2", notes = "Instructions.txt", duplicate = root + "French/vo_GLOBAL.acb";
        const string header = "@UTF test", waves = "AFS2 test", video = "KB2i test", name = "Voice Dub - test";
        const int count = 4, link = (int)FileAttributes.ReparsePoint;
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(temp.FullName, ZIP);
            var mods = new ModLibrary(Path.Combine(temp.FullName, LYRIC), LYRIC);
            _Zip(path, (intro, video));
            _Reject(mods, path);
            _Zip(path, (cue, DATA));
            _Reject(mods, path);
            _Zip(path, (cue, header), (bank, DATA));
            _Reject(mods, path);
            _Zip(path, (cue, header), (intro, DATA));
            _Reject(mods, path);
            _Zip(path, (cue, header), (duplicate, header));
            _Reject(mods, path);
            _Zip(path, (cue, header), (CODE, DATA));
            _Reject(mods, path);
            _Zip(path, (cue, header), (TRAVERSAL, DATA));
            _Reject(mods, path);
            _Zip(path, (cue, header));
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Update)) zip.Entries.Single().ExternalAttributes = link;
            _Reject(mods, path);
            Equal(NONE, mods.List().Count);

            _Zip(path, (notes, DATA), (cue, header), (bank, waves), (intro, video), (effort, header));
            _Reject(new ModLibrary(Path.Combine(temp.FullName, CRYSTAL), CRYSTAL), path);
            var id = LyricMusicMod.Install(mods, path);
            Equal(name, id);
            Equal(count, mods.List().Single().FileCount);
            Equal(NONE, mods.Resolve().Count);
            Equal(false, File.Exists(Path.Combine(mods.Root, id, notes)));
            mods.Toggle(id);
            var files = mods.Resolve();
            Equal(header, File.ReadAllText(files[cue]));
            Equal(waves, File.ReadAllText(files[bank]));
            Equal(header, File.ReadAllText(files[effort]));
            Equal(video, File.ReadAllText(files[intro]));
            mods.Toggle(id);
            Equal(NONE, mods.Resolve().Count);
        }
        finally { temp.Delete(true); }
    }

    internal static void TitleMusic()
    {
        const string archive = "audio.7z", cue = "Music/music.acb", bank = "Music/music.awb";
        const string header = "@UTF test", waves = "AFS2 test", sounds = "content/Sonic_Crytek/Sounds/";
        const string badPath = "../Music/music.acb", duplicate = "Music/MUSIC.ACB";
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(temp.FullName, archive);
            var mods = new ModLibrary(Path.Combine(temp.FullName, LYRIC), LYRIC);
            File.WriteAllText(path, DATA);
            _Reject(mods, path);
            _Music(path, (cue, header));
            _Reject(mods, path);
            _Music(path, (badPath, header), (bank, waves));
            _Reject(mods, path);
            _Music(path, (cue, header), (duplicate, waves));
            _Reject(mods, path);
            _Music(path, (cue, header), (bank, waves), (CODE, DATA));
            _Reject(mods, path);
            _Music(path, (cue, header), (bank, DATA));
            _Reject(mods, path);
            Equal(NONE, mods.List().Count);
            _Music(path, (cue, header), (bank, waves));
            _Reject(new ModLibrary(Path.Combine(temp.FullName, CRYSTAL), CRYSTAL), path);
            var id = LyricMusicMod.Install(mods, path);
            _Reject(mods, path);
            Equal(NONE, mods.Resolve().Count);
            mods.Toggle(id);
            var files = mods.MusicFiles();
            Equal(header, File.ReadAllText(files.Cue!));
            Equal(waves, File.ReadAllText(files.Bank!));
            Equal(files.Bank, mods.Resolve()[sounds + ModLibrary.MUSIC_BANK]);
            mods.Toggle(id);
            Equal(NONE, mods.Resolve().Count);
        }
        finally { temp.Delete(true); }
    }

    private static void _Music(string path, params (string Name, string Text)[] files)
    {
        using var output = File.Create(path);
        using var writer = SevenZipWriter.OpenWriter(output, new SevenZipWriterOptions());
        Array.ForEach(files, file =>
        {
            using var data = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(file.Text));
            writer.Write(file.Name, data, null);
        });
    }

    private static void _MatchingNames(string directory)
    {
        const string folder = "variants", numbered = "First Load (2)";
        const string additional = "content/extra", upper = "OTHER";
        var stream = Path.Combine(directory, STREAM);
        var root = Path.Combine(directory, folder);
        var mods = new ModLibrary(root, LYRIC);
        File.WriteAllText(stream, DATA);
        var first = mods.Install(stream);
        File.WriteAllText(stream, OTHER);
        var second = mods.Install(stream);
        Equal(numbered, second);
        _Reject(mods, stream);
        var items = mods.List();
        Equal(numbered, items.Last().Name);
        Equal(true, items.All(entry => !entry.Enabled && entry.SharedFiles.Single().Winner == null));
        mods.Toggle(first);
        mods.Toggle(second);
        Equal(DATA, File.ReadAllText(mods.Resolve()[TARGET]));
        Equal(first, mods.List().Last().SharedFiles.Single().Winner!.Id);
        mods.Move(second, UP);
        mods = new ModLibrary(root, LYRIC);
        Equal(OTHER, File.ReadAllText(mods.Resolve()[TARGET]));
        var shared = mods.List().First().SharedFiles.Single();
        Equal(TARGET, shared.Path);
        Equal(second, shared.Winner!.Id);
        Equal(first, shared.Providers.Last().Id);
        mods.Toggle(second);
        Equal(first, mods.List().First().SharedFiles.Single().Winner!.Id);

        var zip = Path.Combine(directory, ZIP);
        _Zip(zip, (MANIFEST, INFO), (DUPLICATE, upper), (additional, OTHER));
        var third = mods.Install(zip);
        _Zip(zip, (MANIFEST, INFO), (DUPLICATE, OTHER), (additional, DATA));
        var fourth = mods.Install(zip);
        _Reject(mods, zip);
        mods.Toggle(third);
        mods.Toggle(fourth);
        var files = mods.List().Last().SharedFiles;
        Equal(additional, files.First().Path);
        Equal(third, files.First().Winner!.Id);
        Equal(first, files.Last().Winner!.Id);
        Equal(OTHER, File.ReadAllText(mods.Resolve()[additional]));
        Equal(DATA, File.ReadAllText(mods.Resolve()[DUPLICATE]));
    }

    private static void _Invalid(ModLibrary mods, string zip)
    {
        _Zip(zip, (MANIFEST, INFO), (TRAVERSAL, DATA));
        _Reject(mods, zip);
        Equal(false, File.Exists(Path.Combine(mods.Root, ESCAPE)));
        _Zip(zip, (MANIFEST, INFO), (CODE, DATA));
        _Reject(mods, zip);
        _Zip(zip, (MANIFEST, INFO), (TARGET, DATA), (DUPLICATE, DATA));
        _Reject(mods, zip);
        _Zip(zip, (MANIFEST, WRONG), (TARGET, DATA));
        _Reject(mods, zip);
        _Zip(zip, (MANIFEST, INFO), (DRIVE, DATA));
        _Reject(mods, zip);
        Equal(NONE, mods.Resolve().Count);
    }

    private static void _Reject(ModLibrary mods, string zip)
    {
        var rejected = false;
        try { LyricMusicMod.Install(mods, zip); }
        catch (InvalidDataException) { rejected = true; }

        Equal(true, rejected);
    }

    private static void _Zip(string path, params (string Name, string Text)[] files)
    {
        using var zip = new ZipArchive(File.Create(path), ZipArchiveMode.Create);
        Array.ForEach(files, file =>
        {
            using var writer = new StreamWriter(zip.CreateEntry(file.Name).Open());
            writer.Write(file.Text);
        });
    }
}
