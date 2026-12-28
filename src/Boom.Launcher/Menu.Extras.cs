namespace Boom.Launcher;

internal static unsafe partial class Program
{
    private sealed partial class Menu
    {
        private void _SyncExtras()
        {
            if (view.Page != Page.Extras || MobileHost.Active || view.Extras?.GameIndex == _selected) return;

            int index = _selected;
            var game = Game.All[index];
            var files = _files[index];
            var folder = files == null ? null : library.SaveFolder(game, files.Version);
            var backups = view.InGame || files == null ? null : library.Backups(game, files.Version);
            var section = view.Extras?.Current ?? (view.FromSettings ? ExtraSection.Improvement : (ExtraSection?)null);
            bool suits = game.WiiU && files != null && Formats.Wiiu.LyricAddOn.Available(files.Image);
            view.Extras = new ExtraPages(index, folder, backups, () => preloads.Reset(index), library, suits);
            if (section == null) return;

            int tab = Array.IndexOf(view.Extras.Sections, section.Value);
            if (tab < 0) return;

            view.Extras.Select(tab);
        }
    }
}
