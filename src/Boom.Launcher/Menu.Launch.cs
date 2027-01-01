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

        private void _StartGame(Game game, GameFiles current)
        {
            var info = library.Start(game, current);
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

            if (view.Extras is { Current: ExtraSection.Online } online && online.ConfigureRoom(info.Environment))
            {
                const string logo = "BOOM_REMOTE_LOGO";
                if (online.Room == RoomAction.Create)
                {
                    view.CacheRoomLogo(library.RoomLogo);
                    info.Environment[logo] = library.RoomLogo;
                }

                preloads.Reset(_selected);
            }

            var backups = library.Backups(game, current.Version);
            _message = backups.Play(() => _Launch(this, window, parent, view, _selected, info, preloads.Take(_selected)));
            library.CheckAwards(game, current.Version);
            _controls.Reset();
            _displays[_selected] = library.Displays(game);
            view.RefreshDisplays();
            view.Open(Page.Games);
            view.LoadPreview(_selected, library.Preview(game, _files[_selected]!.Version));
        }
    }
}
