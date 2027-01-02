using System.Runtime.InteropServices;
using static SDL.SDL3;

namespace Boom.Launcher;

internal static unsafe partial class Program
{
    private sealed partial class Menu
    {
        private void _BindGame(Game game, bool replace)
        {
#if IOS
            if ((replace || !library.HasBuild(game)) && IosImport.TryBegin(game))
            {
                view.Pause(release: true);
                _importIndex = _selected;
                return;
            }
#endif

            if (AndroidHost.HasPicker && (replace || !library.HasBuild(game)))
            {
                _PickAndroid(game);
                return;
            }

            view.Pause();
            if (MobileHost.Active) _AcceptFiles(game, library.Import(game));
            else _ChooseFiles(game);
        }

        private void _AcceptFiles(Game game, GameFiles current)
        {
            library.Bind(game, current);
            _keys.Keep();
            preloads.Reset(_selected);
            _files[_selected] = current;
            view.Relink[_selected] = false;
            view.Rebind(_selected);
            if (MobileHost.Active) view.LoadPreview(_selected, library.Preview(game, current.Version));
            view.Open(Page.Games);
            if (MobileHost.Active) return;

            if (!LocalBuild.CanPrepare(game))
            {
                view.NeedsBuild[_selected] = !library.HasBuild(game, current.Version);
                return;
            }

            _Prepare(game);
        }

        private static string? _ClipboardInvite()
        {
            const int limit = 256;
            var text = Unsafe_SDL_GetClipboardText();
            if (text == null) return null;

            try
            {
                var data = MemoryMarshal.CreateReadOnlySpanFromNullTerminated(text);
                return data.Length <= limit ? System.Text.Encoding.UTF8.GetString(data) : null;
            }
            finally { SDL_free(text); }
        }

        private void _StartGame(Game game, GameFiles current)
        {
            const string invalid = "Copy the host's complete LAN invitation, then select Join LAN Game.";
            var room = view.Extras is { Current: ExtraSection.Online, Room: not RoomAction.Local } online ? online : null;
            var info = library.Start(game, current, lan: room != null);
            if (MobileHost.Active)
            {
                if (MobileHost.Ios) QueueGame(info);
                view.Loading(_selected, false);
                view.Pause(release: true);
                if (MobileHost.Ios) return;

                _suspended = AndroidHost.Launch(game, info);
                if (!_suspended) _message = STARTUP_ERROR;
                view.Open(Page.Games);
                return;
            }

            if (room != null)
            {
                if (!room.ConfigureRoom(info.Environment, _ClipboardInvite))
                {
                    _message = invalid;
                    return;
                }

                preloads.Reset(_selected);
                _message = _Launch(this, window, parent, view, _selected, info, null);
            }
            else
            {
                var backups = library.Backups(game, current.Version);
                _message = backups.Play(() => _Launch(this, window, parent, view, _selected, info, preloads.Take(_selected)));
                library.CheckAwards(game, current.Version);
            }

            _controls.Reset();
            _displays[_selected] = library.Displays(game);
            view.RefreshDisplays();
            view.Open(Page.Games);
            view.LoadPreview(_selected, library.Preview(game, _files[_selected]!.Version));
        }
    }
}
