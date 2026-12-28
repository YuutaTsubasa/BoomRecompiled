using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class CoopLayoutTests
{
    internal static void Preferences()
    {
        const string prefix = "Boom-Coop-";
        var work = Directory.CreateTempSubdirectory(prefix);
        try
        {
            var library = new Library(work.FullName);
            var game = Game.All.First();
            var path = library.ControlPath(game);
            library.SaveLayout(game, ScreenMode.Windows);
            var layout = new CoopLayout(path);

            Array.ForEach(Enum.GetValues<ScreenMode>(), mode =>
            {
                var expected = mode == ScreenMode.Single ? ScreenMode.SideBySide : mode;
                Equal((expected, false), layout.Update(true, mode, true));
                Equal((ScreenMode.Single, false), layout.Update(true, ScreenMode.Single, false));
                Equal((mode, true), layout.Update(false, ScreenMode.Single, false));
            });

            Equal(true, layout.Save(ScreenMode.Single));
            var reopened = new CoopLayout(path);
            Equal((ScreenMode.Single, false), reopened.Update(true, ScreenMode.Inset, false));
            Equal(true, reopened.Save(ScreenMode.DualFullscreen));
            Equal((ScreenMode.Inset, false), reopened.Update(false, ScreenMode.DualFullscreen, false));
            Equal((ScreenMode.DualFullscreen, false), layout.Update(true, ScreenMode.Single, false));
            Equal(ScreenMode.Windows, library.Layout(game));
            Equal(true, layout.Active);
            Equal((ScreenMode.Single, false), layout.Update(false, ScreenMode.SideBySide, true));
            Equal(false, layout.Active);
        }
        finally { work.Delete(true); }
    }

    internal static void Requests()
    {
        Array.ForEach(Enum.GetValues<ScreenMode>(), mode =>
        {
            void Verify(bool coop, bool confirm)
            {
                var request = new MenuPipe.Request(mode, coop, confirm);
                Equal(true, MenuPipe.TryRequest(request.Signal, out var decoded));
                Equal(request, decoded);
                Equal<int?>(null, MenuPipe.ReadRate(request.Signal));
                Equal(!coop, MenuPipe.TryLayout(request.Signal, out _));
            }

            Verify(false, false);
            Verify(true, false);
            Verify(true, true);
        });
        const int stopped = 0;
        Equal(false, MenuPipe.TryRequest(MenuPipe.Rate(stopped), out _));
        Equal(false, MenuPipe.TryRequest(MenuPipe.Rate(int.MaxValue), out _));
        Equal(false, MenuPipe.TryRequest(MenuPipe.Notice.Separate, out _));
        Equal(false, MenuPipe.TryRequest(MenuPipe.Notice.Cancel, out _));
    }
}
