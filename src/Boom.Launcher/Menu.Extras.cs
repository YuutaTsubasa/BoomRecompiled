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
            if (_action == MenuAction.GameUpdate) _SwitchUpdate();
            if (_action == MenuAction.AddOn && view.Extras is { } extra) _SelectAddOn(extra);
            if (_action != MenuAction.Mod || view.Mods is not { } mods) return;

            _ManageMod(mods);
        }

        private void _SwitchUpdate()
        {
            const string missing = "Select Rise of Lyric first.", busy = "Wait for game preparation to finish.";
            const string failed = "Could not open the update. Check the folder and file permissions.";
            const string updated = "Rise of Lyric 1.1.0 (v16) selected.", original = "Original Rise of Lyric selected.";
            if (view.InGame) return;

            if (_files[_selected] is not { } current) { _message = missing; return; }

            if (_build.Index == _selected || view.Queued[_selected]) { _message = busy; return; }

            try
            {
                var next = current.ToggleUpdate(() => _Choose(window, string.Empty, string.Empty, string.Empty, directory: true));
                if (next == null) return;

                _AcceptFiles(Game.All[_selected], next);
                _message = next.Version == WiiUContent.PATCH_VERSION ? updated : original;
            }
            catch (InvalidDataException ex) { _message = ex.Message; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                _message = failed;
            }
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
                preloads.Reset(index);
                if (!LocalBuild.Portable || !game.WiiU || files == null) return;

                view.NeedsBuild[index] = !library.HasBuild(game, files.Version);
            }

            view.Extras = new ExtraPages(index, folder, backups, Reset, library, files?.Version ?? Formats.Wiiu.WiiUContent.BASE_VERSION);
            if (section == null) return;

            int tab = Array.IndexOf(view.Extras.Sections, section.Value);
            if (tab < 0) return;

            view.Extras.Select(tab);
        }
    }
}
