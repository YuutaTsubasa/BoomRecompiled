using Boom.Formats.Wiiu;
using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class SuitTests
{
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

    internal static void LegacyPreference(string root, Library library, Game game, GameFiles files)
    {
        if (!game.WiiU) return;

        const string folder = "launcher", legacy = "rol.luminous-suits";
        var settings = Directory.CreateDirectory(Path.Combine(root, folder));
        File.WriteAllText(Path.Combine(settings.FullName, legacy), bool.TrueString);
        Equal(false, library.Start(game, files).ArgumentList.Contains(LyricAddOn.OPTION));
    }
}
