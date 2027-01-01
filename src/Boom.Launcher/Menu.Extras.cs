using Boom.Formats.Wiiu;

namespace Boom.Launcher;

internal static unsafe partial class Program
{
    private sealed partial class Menu
    {
        private void _ManageContent()
        {
            _SyncExtras();
            _SyncMods();
            if (_action == MenuAction.JoinRoom) _JoinRoom();
            if (_action == MenuAction.AddOn && view.Extras is { } extra) _SelectAddOn(extra);
            if (_action != MenuAction.Mod || view.Mods is not { } mods) return;

            _ManageMod(mods);
        }

        private void _JoinRoom()
        {
            const string guest = "Boom.Remote.html", error = "Could not open the guest page. Check your default browser and file permissions.";
            try
            {
                view.CacheRoomLogo(library.RoomLogo);
                using var stream = typeof(Wiiu.CrystalLink).Assembly.GetManifestResourceStream(guest);
                if (stream == null || !SDL.SDL3.SDL_OpenURL(library.GuestPage(stream))) _message = error;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _message = error; }
        }

        private void _SelectAddOn(ExtraPages page)
        {
            const string label = "Matching US DLC ticket (title.tik)", pattern = "tik";
            const string error = "Could not open the DLC picker.";
            if (page.AddOn)
            {
                page.SetAddOn(null, null);
                return;
            }

            try
            {
                var folder = _Choose(window, string.Empty, string.Empty, string.Empty, directory: true);
                if (folder == null || page.SetAddOn(folder, null) != AddOnStatus.MissingTicket) return;

                var ticket = _Choose(window, label, pattern, folder);
                if (ticket != null) page.SetAddOn(folder, ticket);
            }
            catch (InvalidOperationException) { _message = error; }
        }

        private void _SyncExtras()
        {
            if (view.Page != Page.Extras || MobileHost.Active || view.Extras?.GameIndex == _selected) return;

            int index = _selected;
            var game = Game.All[index];
            var files = _files[index];
            var folder = files == null ? null : library.SaveFolder(game, files.Version);
            var backups = view.InGame || files == null ? null : library.Backups(game, files.Version);
            var section = view.Extras?.Current ?? (view.FromSettings ? ExtraSection.Improvement : (ExtraSection?)null);
            void Reset()
            {
                _native60 = library.Native60;
                preloads.Reset(index);
                if (!LocalBuild.Portable || !game.WiiU || files == null) return;

                view.NeedsBuild[index] = !library.HasBuild(game, files.Version);
            }

            view.Extras = new ExtraPages(index, folder, backups, Reset, library,
                files?.Version ?? Formats.Wiiu.WiiUContent.BASE_VERSION, view.InGame);
            if (section == null) return;

            int tab = Array.IndexOf(view.Extras.Sections, section.Value);
            if (tab < 0) return;

            view.Extras.Select(tab);
        }
    }
}
