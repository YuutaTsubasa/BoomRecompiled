using SDL;
using static SDL.SDL3;

namespace Boom.Launcher;

internal static unsafe partial class Program
{
    private sealed partial class Menu
    {
        private int? _importIndex;
        private bool _exporting = false;
        private bool Transferring => _importIndex != null || _exporting;

        private void _PickAndroid(Game game)
        {
            view.Pause(release: true);
            AndroidHost.BeginImport(game);
            _importIndex = _selected;
        }

        private void _PollAndroid()
        {
            if (_importIndex is not { } index || !AndroidHost.PollImport(out var imported, out var error)) return;

            _importIndex = null;
            _selected = index;
            _message = error ?? EMPTY_MESSAGE;
            view.Open(Page.Games);
            if (!imported) return;

            var game = Game.All[index];
            try { _AcceptFiles(game, library.Import(game)); }
            catch (Exception) { _message = IMAGE_ERROR; }
        }

#if BOOM_PORTABLE
        private const int ANDROID_TARGET = 0, PERSONALIZE = 2;
        private const string WAIT = "Wait for game preparation to finish.";
        private const string IPA_LABEL = "Original unsigned iOS preview", IPA_EXTENSION = "ipa";
        private const string EXPORT_TITLE = "Mobile Export", PREPARING = "Preparing private files...";
        private const string EXPORT_FAILED = "Export failed. Check the image, free space and file permissions.";
        private MobileJob? _export;

        private void _BeginExport()
        {
            if (_build.Index != null || _pending.Count != 0)
            {
                _message = WAIT;
                return;
            }

            view.Pause(release: true);
            try
            {
                if (view.ExportTarget == PERSONALIZE)
                {
                    var ipa = _Choose(window, IPA_LABEL, IPA_EXTENSION, root);
                    if (ipa == null) return;

                    _ExportResult(PortableHost.Personalize(ipa));
                    return;
                }

                var game = Game.All[_selected];
                var files = _ChooseFiles(window, game, Path.Combine(root, IMAGE_DIRECTORY));
                if (files == null) return;

                files.Validate(game);
                Array.ForEach(Game.Indices, preloads.Reset);
                _export = new MobileJob(game, files, view.ExportTarget == ANDROID_TARGET);
                _exporting = true;
                _message = PREPARING;
            }
            catch (Exception ex) { _ExportResult(ex.Message); }
        }

        private void _PollExport()
        {
            if (_export == null) return;

            _message = _export.Stage;
            if (!_export.Finished(out var result)) return;

            _export.Dispose();
            _export = null;
            _exporting = false;
            _ExportResult(result ?? EXPORT_FAILED);
        }

        private void _ExportResult(string text)
        {
            _message = EMPTY_MESSAGE;
            SDL_ShowSimpleMessageBox(SDL_MessageBoxFlags.SDL_MESSAGEBOX_INFORMATION, EXPORT_TITLE, text, window);
            _FlushInput();
        }
#endif
    }
}
