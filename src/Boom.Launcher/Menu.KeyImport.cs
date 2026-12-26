using System.Runtime.InteropServices;
using System.Security.Cryptography;
using SDL;
using static SDL.SDL3;
using static SDL.SDL_Scancode;

namespace Boom.Launcher;

internal static unsafe partial class Program
{
    private sealed partial class Menu
    {
        private const string COMMON_TITLE = "Wii U Common Key", DISC_TITLE = "Disc Key";
        private const string INVALID_PASTE = "Copy exactly 32 hex digits (0-9, A-F) and try again.";
        private const string INVALID_FILE = "Choose a 16-byte binary file or copy the text and use Paste Key.";
        private const string KEY_ERROR = "Could not import the game. Check the image, both keys and file permissions.";
        private readonly KeyImport _keys = library.NewKeyImport();
        private GameFiles? _selection;
        private bool _forExport;

        private void _ChooseFiles(Game game, bool export = false)
        {
            var path = _Choose(window, game.WiiU ? WII_FILTER : CTR_FILTER,
                game.WiiU ? WII_PATTERN : CTR_PATTERN, Path.Combine(root, IMAGE_DIRECTORY));
            if (path == null) return;

            _forExport = export;
            var files = GameFiles.FromImage(game, path);
            if (game.WiiU && export && _files[_selected] is { } linked && linked.Image == files.Image)
                files = linked;

            _ContinueSelection(game, files);
        }

        private void _ContinueSelection(Game game, GameFiles files)
        {
            if (game.WiiU && (!KeyImport.Binary(files.DiscKey) || !KeyImport.Binary(files.CommonKey)))
            {
                _selection = files;
                view.KeyTitle = KeyImport.Binary(files.DiscKey) ? COMMON_TITLE : DISC_TITLE;
                view.FocusKey = KeyChoice.File;
                view.KeyError = null;
                _FlushInput();
                return;
            }

            _selection = null;
            view.KeyTitle = null;
            try
            {
#if BOOM_PORTABLE
                if (_forExport)
                {
                    files.Validate(game);
                    Array.ForEach(Game.Indices, preloads.Reset);
                    _export = new MobileJob(game, files, view.ExportTarget == ANDROID_TARGET);
                    _exporting = true;
                    _message = PREPARING;
                    return;
                }
#endif
                _AcceptFiles(game, files);
            }
            finally
            {
                if (!_exporting) _keys.Discard();
            }
        }

        private void _CancelKeys()
        {
            view.KeyTitle = null;
            _selection = null;
            _keys.Discard();
        }

        private void _SelectKey(GameFiles files, KeyChoice choice)
        {
            if (choice == KeyChoice.Cancel)
            {
                _CancelKeys();
                return;
            }

            try
            {
                var disc = !KeyImport.Binary(files.DiscKey);
                string? path;
                if (choice == KeyChoice.Paste)
                {
                    path = _PasteKey();
                    if (path == null) view.KeyError = INVALID_PASTE;
                }
                else
                {
                    path = _Choose(window, disc ? DISC_FILTER : COMMON_FILTER,
                        disc ? DISC_PATTERN : COMMON_PATTERN, Path.GetDirectoryName(files.Image)!);
                    if (path != null && !KeyImport.Binary(path))
                    {
                        view.KeyError = INVALID_FILE;
                        return;
                    }
                }

                if (path == null) return;

                var next = disc ? new GameFiles(files.Image, path, files.CommonKey) : new GameFiles(files.Image, files.DiscKey, path);
                _ContinueSelection(Game.All[_selected], next);
            }
            catch (Exception)
            {
                _CancelKeys();
                _message = KEY_ERROR;
            }
        }

        private string? _PasteKey()
        {
            var text = Unsafe_SDL_GetClipboardText();
            if (text == null) return null;

            var data = MemoryMarshal.CreateReadOnlySpanFromNullTerminated(text);
            try { return _keys.Paste(data); }
            finally
            {
                CryptographicOperations.ZeroMemory(new Span<byte>(text, data.Length));
                SDL_free(text);
            }
        }

        private static bool _PasteShortcut(SDL_KeyboardEvent key) => !key.repeat && key.scancode == SDL_SCANCODE_V &&
            (OperatingSystem.IsMacOS()
                ? key.mod.HasFlag(SDL_Keymod.SDL_KMOD_LGUI) || key.mod.HasFlag(SDL_Keymod.SDL_KMOD_RGUI)
                : key.mod.HasFlag(SDL_Keymod.SDL_KMOD_LCTRL) || key.mod.HasFlag(SDL_Keymod.SDL_KMOD_RCTRL));

        private KeyChoice? _KeyPointer(SDL_Event e, bool move)
        {
            SDL_ConvertEventToRenderCoordinates(renderer, &e);
            var hit = move ? view.KeyAt(e.motion.x, e.motion.y) : view.KeyAt(e.button.x, e.button.y);
            if (hit.HasValue) view.FocusKey = hit.Value;
            return !move && e.button.button == SDL_BUTTON_LEFT ? hit : null;
        }

        private KeyChoice? _KeyChoice(SDL_Event e)
        {
            var type = (SDL_EventType)e.type;
            if (type is SDL_EventType.SDL_EVENT_MOUSE_MOTION or SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN)
                return _KeyPointer(e, type == SDL_EventType.SDL_EVENT_MOUSE_MOTION);

            if (type == SDL_EventType.SDL_EVENT_KEY_DOWN && _PasteShortcut(e.key)) return KeyChoice.Paste;

            switch (_Key(e, false))
            {
                case SDL_SCANCODE_LEFT or SDL_SCANCODE_UP:
                    view.FocusKey = view.FocusKey == KeyChoice.File ? KeyChoice.Cancel : view.FocusKey - 1;
                    break;
                case SDL_SCANCODE_RIGHT or SDL_SCANCODE_DOWN:
                    view.FocusKey = view.FocusKey == KeyChoice.Cancel ? KeyChoice.File : view.FocusKey + 1;
                    break;
                case SDL_SCANCODE_RETURN: return view.FocusKey;
                case SDL_SCANCODE_ESCAPE: return KeyChoice.Cancel;
            }

            return null;
        }
    }
}
