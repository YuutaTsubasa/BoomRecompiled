using Boom.Formats.Wiiu;
using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class SuitTests
{
    private const int FIRST = 0, STEP = 1;
    private const string DLC = "dlc", CODE = "code", BAD = "not an add-on", APP = "app.xml";

    internal static void Gameplay()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var library = new Library(temp.FullName);
            var index = Array.FindIndex(Game.All, game => game.WiiU);
            int resets = FIRST;
            ExtraPages Open(bool available)
            {
                var page = new ExtraPages(index, null, null, () => resets++, library, available);
                page.Select(Array.IndexOf(page.Sections, ExtraSection.Improvement));
                page.SelectRow(Array.IndexOf(page.Items, Improvement.Suits));
                return page;
            }

            Equal(false, LyricAddOn.Available(temp.FullName));
            var code = Directory.CreateDirectory(Path.Combine(temp.FullName, DLC, CODE));
            File.WriteAllText(Path.Combine(code.FullName, APP), BAD);
            Equal(false, LyricAddOn.Available(temp.FullName));
            var missing = Open(false);
            Equal(false, missing.Actionable);
            missing.Move(STEP, false, false, true);
            Equal(false, library.SuitsEnabled);
            Equal(FIRST, resets);
            var options = Open(true);
            Equal(true, options.Actionable);
            Equal(false, options.Suits);
            options.Move(STEP, false, false, true);
            Equal(true, Open(true).Suits);
            Equal(false, Open(false).Suits);
            Equal(STEP, resets);
            options.Move(STEP, false, false, true);
            Equal(false, Open(true).Suits);
            Array.ForEach(Game.Indices.Where(i => i != index).ToArray(), card =>
            {
                var page = new ExtraPages(card, null, null, null, library, true);
                Equal(false, page.Items.Contains(Improvement.Suits));
            });
        }
        finally { temp.Delete(true); }
    }
}
