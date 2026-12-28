using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class SaveTests
{
    private const int EMPTY = 0, US = 1, EU = 2, KEPT = 5, CHANGES = 7, BOTH = 2;
    private const string FIRST = "game_01.sav", SECOND = "game_02.sav", THIRD = "game_03.sav";
    private const string ORIGINAL = "original", CURRENT = "current", ERROR = "failed", OTHER = "other";
    private const string CARD = "game_save.dat", MARKER = "save.formatted", FORMATTED = "formatted";
    private const string HISTORY = "backups", EXTENSION = ".bak";

    internal static void Backups()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var library = new Library(root.FullName);
            _Console(library);
            Array.ForEach(Game.All.Where(game => !game.WiiU).ToArray(), game => _Card(library, game));
        }
        finally { root.Delete(true); }
    }

    private static void _ConfirmDialog(Library library, Game game, SaveBackups saves, string folder, string first)
    {
        bool reset = false;
        var page = new ExtraPages(Array.IndexOf(Game.All, game), folder, saves, () => reset = true, library);
        page.Select(Array.IndexOf(page.Sections, ExtraSection.Backups));
        Equal(false, page.CanRestore);
        page.SelectRow(page.Backups.Length - US);
        Equal(true, page.CanRestore);
        page.Move(EMPTY, false, false, true);
        Equal(true, page.Confirming);
        Equal(false, page.Accept);
        page.Resolve(true);
        Equal(false, reset);
        Equal(CURRENT, File.ReadAllText(first));
        page.Move(EMPTY, false, false, true);
        page.Accept = true;
        page.Resolve(false);
        Equal(false, page.Confirming);
        Equal(false, reset);
        Equal(CURRENT, File.ReadAllText(first));
    }

    private static void _Console(Library library)
    {
        var game = Game.All.First(game => game.WiiU);
        var saves = library.Backups(game, US);
        var folder = library.SaveFolder(game, US);
        var first = Path.Combine(folder, FIRST);
        var second = Path.Combine(folder, SECOND);
        var third = Path.Combine(folder, THIRD);
        var ignored = Path.Combine(folder, CARD);
        Equal(folder, library.SaveFolder(game, EU));
        Equal(EMPTY, saves.List().Length);
        Equal(string.Empty, saves.Play(() => string.Empty));
        Equal(EMPTY, saves.List().Length);
        Directory.CreateDirectory(folder);
        File.WriteAllText(ignored, OTHER);
        File.WriteAllText(first, ORIGINAL);
        File.WriteAllText(third, ORIGINAL);
        Equal(string.Empty, saves.Play(() =>
        {
            File.WriteAllText(first, CURRENT);
            File.WriteAllText(second, CURRENT);
            File.Delete(third);
            return string.Empty;
        }));
        var history = saves.List();
        Equal(BOTH, history.Length);
        Equal(BOTH, history.First().FileCount);
        Equal(true, history.First().Current);
        Equal(false, history.Last().Current);
        Equal(string.Empty, saves.Play(() =>
        {
            Equal(true, saves.Restore(history.Last()) != null);
            return string.Empty;
        }));
        Equal(BOTH, saves.List().Length);
        _ConfirmDialog(library, game, saves, folder, first);
        File.WriteAllText(first, OTHER);
        if (OperatingSystem.IsWindows())
        {
            using var denyDelete = File.OpenRead(second);
            Equal(true, saves.Restore(history.Last()) != null);
            Equal(OTHER, File.ReadAllText(first));
            Equal(CURRENT, File.ReadAllText(second));
        }

        Equal(null, saves.Restore(history.Last()));
        Equal(ORIGINAL, File.ReadAllText(first));
        Equal(false, File.Exists(second));
        Equal(ORIGINAL, File.ReadAllText(third));
        Equal(OTHER, File.ReadAllText(ignored));
        Equal(null, saves.Restore(saves.List().First()));
        Equal(OTHER, File.ReadAllText(first));
        Equal(CURRENT, File.ReadAllText(second));
        Equal(false, File.Exists(third));
        Array.ForEach(Enumerable.Range(1, CHANGES).ToArray(), step =>
        {
            File.WriteAllText(first, step.ToString());
            Equal(string.Empty, saves.Play(() => string.Empty));
        });
        Equal(KEPT, saves.List().Length);
        Equal(true, saves.Restore(history.Last()) != null);
        Equal(CHANGES.ToString(), File.ReadAllText(first));
    }

    private static void _Card(Library library, Game game)
    {
        var folder = library.SaveFolder(game, US);
        var run = Directory.CreateDirectory(folder).Parent!.FullName;
        var card = Path.Combine(folder, CARD);
        var marker = Path.Combine(run, MARKER);
        var saves = library.Backups(game, US);
        var foreign = library.Backups(game, EU);
        Equal(string.Empty, saves.Play(() =>
        {
            File.WriteAllText(card, ORIGINAL);
            return string.Empty;
        }));
        var entry = saves.List().Single();
        Equal(false, entry.Current);
        Equal(EMPTY, foreign.List().Length);
        Equal(true, foreign.Restore(entry) != null);
        Equal(null, saves.Restore(entry));
        Equal(FORMATTED, File.ReadAllText(marker));
        Equal(true, saves.List().Single().Current);
        Equal(ERROR, saves.Play(() =>
        {
            File.WriteAllText(card, CURRENT);
            return ERROR;
        }));
        Equal(false, saves.List().Single().Current);
        var path = Path.Combine(run, HISTORY, entry.Id + EXTENSION);
        File.WriteAllText(path, ERROR);
        Equal(true, saves.Restore(entry) != null);
        Equal(CURRENT, File.ReadAllText(card));
        Equal(EMPTY, saves.List().Length);
        Equal(true, saves.Error != null);
        _Link(card, marker, saves);
    }

    private static void _Link(string card, string target, SaveBackups saves)
    {
        File.Delete(card);
        try { File.CreateSymbolicLink(card, target); }
        catch (UnauthorizedAccessException) { return; }
        catch (IOException) when (OperatingSystem.IsWindows()) { return; }

        Equal(true, saves.Play(() => string.Empty).Length > 0);
        Equal(FORMATTED, File.ReadAllText(target));
    }
}
