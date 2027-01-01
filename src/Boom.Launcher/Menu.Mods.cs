using Boom.Formats;
using static SDL.SDL3;

namespace Boom.Launcher;

internal static unsafe partial class Program
{
    private sealed partial class Menu
    {
        private const string MOD_ZIP_LABEL = "Mod package", MOD_ZIP_PATTERN = "zip";
        private const string MOD_WII_LABEL = "Rise of Lyric mods (ZIP, .wiiu.stream or music 7z)";
        private const string MOD_WII_PATTERN = "zip;stream;7z";
        private const string MOD_ERROR = "Could not access mods. Check the folder and file permissions.";
        private const string FOLDER_ERROR = "The mods folder could not be opened.";
        private const int HIGHER = -1, LOWER = 1;

        private void _SyncMods()
        {
            if (view.Page != Page.Mods || view.Mods?.Game == _selected) return;

            view.Mods = new ModBrowser(_selected);
            _WithMods(view.Mods, refresh: true);
        }

        private void _ManageMod(ModBrowser browser)
        {
            if (browser.Command == ModCommand.Toggle && browser.Current is { Error: { } error })
            {
                _message = error;
                return;
            }

            if (!browser.Confirm()) return;

            _WithMods(browser, refresh: false);
        }

        private void _WithMods(ModBrowser browser, bool refresh)
        {
            var game = Game.All[_selected];
            try
            {
                if (!refresh) preloads.Reset(_selected);
                var storage = library.Mods(game);
                var watchMusic = !refresh && game.WiiU && browser.Command is
                    ModCommand.Toggle or ModCommand.Remove or ModCommand.Raise or ModCommand.Lower or ModCommand.Refresh;
                var previous = watchMusic ? storage.MusicFiles() : default;
                string? id = refresh ? null : _Command(browser, storage, game);
                if (watchMusic && (browser.Command == ModCommand.Refresh || previous != storage.MusicFiles()))
                    view.Rebind(_selected);
                browser.Reload(storage.List(), id);
            }
            catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException)
            {
                _message = ex.Message;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _message = MOD_ERROR;
            }
        }

        private string _InstallMod(ModLibrary storage, Game game, string path)
        {
            const string installing = "Installing mod. Large packages may take a few minutes.";
            _message = installing;
            _Draw();
            var job = Task.Run(() =>
            {
#if BOOM_DESKTOP
                if (game.WiiU) return LyricMusicMod.Install(storage, path);

#endif
                return storage.Install(path);
            });
            EventPump.RunUntil(() =>
            {
                SDL_PumpEvents();
                if (job.IsCompleted) return true;

                SDL_Delay(PUMP_DELAY_MS);
                return false;
            });
            _FlushInput();
            _message = EMPTY_MESSAGE;
            return job.GetAwaiter().GetResult();
        }

        private string? _Command(ModBrowser browser, ModLibrary storage, Game game)
        {
            switch (browser.Command)
            {
                case ModCommand.Install:
                    var path = game.WiiU
                        ? _Choose(window, MOD_WII_LABEL, MOD_WII_PATTERN, string.Empty)
                        : _Choose(window, MOD_ZIP_LABEL, MOD_ZIP_PATTERN, string.Empty);
                    return path == null ? null : _InstallMod(storage, game, path);
                case ModCommand.Folder:
                    Directory.CreateDirectory(storage.Root);
                    if (!SDL_OpenURL(new Uri(storage.Root).AbsoluteUri)) _message = FOLDER_ERROR;
                    break;
                case ModCommand.Toggle:
                    storage.Toggle(browser.Current!.Value.Id);
                    break;
                case ModCommand.Raise or ModCommand.Lower:
                    storage.Move(browser.Current!.Value.Id, browser.Command == ModCommand.Raise ? HIGHER : LOWER);
                    break;
                case ModCommand.Remove:
                    storage.Remove(browser.Current!.Value.Id);
                    break;
            }

            return null;
        }
    }
}
