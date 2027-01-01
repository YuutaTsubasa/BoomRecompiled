using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Boom.Formats.Wiiu;
using SDL;
using static SDL.SDL3;
using static SDL.SDL_Scancode;

namespace Boom.Launcher;

internal static unsafe partial class Program
{
    private sealed partial class Menu
    {
        private const string DISC_EXTENSION = ".wux", ARCHIVE_EXTENSION = ".wua", RPX_EXTENSION = ".rpx";
        private const string SOURCE_ERROR = "Choose a WUX, WUA or WiiULauncher.rpx from your own US copy.";
        private const string SOURCE_READ_ERROR = "Could not read the game. Check the source and file permissions.";
        private const string EXPORT_ERROR = "Mobile Export requires a WUX and both keys.";
        private const string INVALID_PASTE = "Copy exactly 32 hex digits (0-9, A-F) and try again.";
        private const string INVALID_FILE = "Choose a 16-byte binary file or copy the text and use Paste Key.";
        private const string KEY_ERROR = "Could not import the game. Check the image, both keys and file permissions.";
        private readonly KeyImport _keys = library.NewKeyImport();
        private GameFiles? _selection;
        private bool _forExport;

        private void _ChooseFiles(Game game, bool export = false)
        {
            _forExport = export;
            if (game.WiiU && !export)
            {
                view.OpenPrompt(ImportPrompt.Source);
                _FlushInput();
                return;
            }

            var path = _Choose(window, game.WiiU ? EXPORT_FILTER : string.Format(CTR_FILTER, game.Name),
                game.WiiU ? EXPORT_PATTERN : CTR_PATTERN, Path.Combine(root, IMAGE_DIRECTORY));
            if (path == null) return;

            if (game.WiiU && !Path.GetExtension(path).Equals(DISC_EXTENSION, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(EXPORT_ERROR);

            var files = GameFiles.FromImage(game, path);
            if (game.WiiU && export && _files[_selected] is { } linked && linked.Image == files.Image)
                files = linked;

            _ContinueSelection(game, files);
        }

        private void _SelectSource(bool directory)
        {
            try
            {
                var path = _Choose(window, WII_FILTER, WII_PATTERN, Path.Combine(root, IMAGE_DIRECTORY), directory);
                if (path == null) return;

                if (directory ? !Directory.Exists(path) : !File.Exists(path))
                    throw new InvalidDataException(SOURCE_READ_ERROR);

                if (!directory && Path.GetExtension(path).ToLowerInvariant() is not (DISC_EXTENSION or ARCHIVE_EXTENSION or RPX_EXTENSION))
                    throw new InvalidDataException(SOURCE_ERROR);

                var game = Game.All[_selected];
                _ContinueSelection(game, GameFiles.FromImage(game, path));
            }
            catch (Exception ex)
            {
                view.OpenPrompt(ImportPrompt.Source);
                view.ImportError = ex is InvalidDataException or InvalidOperationException ? ex.Message : SOURCE_READ_ERROR;
            }
        }

        private void _ContinueSelection(Game game, GameFiles files)
        {
            if (game.WiiU && !WiiUContent.IsUnpacked(files.Image) && (!KeyImport.Binary(files.DiscKey) || !KeyImport.Binary(files.CommonKey)))
            {
                if (_selection == null)
                {
                    using var image = new WuxImage(files.Image);
                    WiiUContent.ValidateProduct(image.ReadProductCode());
                }

                _selection = files;
                view.OpenPrompt(KeyImport.Binary(files.DiscKey) ? ImportPrompt.CommonKey : ImportPrompt.DiscKey);
                _FlushInput();
                return;
            }

            _selection = null;
            view.Prompt = null;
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

        private void _CancelImport()
        {
            view.Prompt = null;
            _selection = null;
            _keys.Discard();
        }

        private void _SelectImport(ImportChoice choice)
        {
            if (choice == ImportChoice.Cancel)
            {
                _CancelImport();
                return;
            }

            if (view.Prompt == ImportPrompt.Card)
            {
                _CancelImport();
                _OpenGame(replace: true);
                return;
            }

            if (_selection is not { } files)
            {
                _SelectSource(choice == ImportChoice.Alternate);
                return;
            }

            _SelectKey(files, choice == ImportChoice.Alternate);
        }

        private void _SelectKey(GameFiles files, bool paste)
        {
            try
            {
                var disc = !KeyImport.Binary(files.DiscKey);
                string? path;
                if (paste)
                {
                    path = _PasteKey();
                    if (path == null) view.ImportError = INVALID_PASTE;
                }
                else
                {
                    path = _Choose(window, disc ? DISC_FILTER : COMMON_FILTER,
                        disc ? DISC_PATTERN : COMMON_PATTERN, Path.GetDirectoryName(files.Image)!);
                    if (path != null && !KeyImport.Binary(path))
                    {
                        view.ImportError = INVALID_FILE;
                        return;
                    }
                }

                if (path == null) return;

                var next = disc ? new GameFiles(files.Image, path, files.CommonKey) : new GameFiles(files.Image, files.DiscKey, path);
                _ContinueSelection(Game.All[_selected], next);
            }
            catch (Exception)
            {
                _CancelImport();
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

        private ImportChoice? _ImportPointer(SDL_Event e, bool move)
        {
            SDL_ConvertEventToRenderCoordinates(renderer, &e);
            var hit = move ? view.ImportAt(e.motion.x, e.motion.y) : view.ImportAt(e.button.x, e.button.y);
            if (hit.HasValue) view.ImportFocus = hit.Value;
            return !move && e.button.button == SDL_BUTTON_LEFT ? hit : null;
        }

        private ImportChoice? _ImportChoice(SDL_Event e)
        {
            var type = (SDL_EventType)e.type;
            if (type is SDL_EventType.SDL_EVENT_MOUSE_MOTION or SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN)
                return _ImportPointer(e, type == SDL_EventType.SDL_EVENT_MOUSE_MOTION);

            if (type == SDL_EventType.SDL_EVENT_KEY_DOWN && _PasteShortcut(e.key))
                return _selection == null ? null : ImportChoice.Alternate;

            switch (_Key(e, false))
            {
                case SDL_SCANCODE_LEFT or SDL_SCANCODE_UP:
                    view.MoveImport(false);
                    break;
                case SDL_SCANCODE_RIGHT or SDL_SCANCODE_DOWN:
                    view.MoveImport(true);
                    break;
                case SDL_SCANCODE_RETURN: return view.ImportFocus;
                case SDL_SCANCODE_ESCAPE: return ImportChoice.Cancel;
            }

            return null;
        }
    }
}
