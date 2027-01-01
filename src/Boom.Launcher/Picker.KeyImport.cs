using SDL;
using static SDL.SDL3;

namespace Boom.Launcher;

internal enum ImportPrompt { Source, DiscKey, CommonKey, Card }
internal enum ImportChoice { File, Alternate, Cancel }

internal sealed unsafe partial class Picker
{
    private const int IMPORT_LEFT = 282, IMPORT_WIDTH = 224, IMPORT_STEP = 246, IMPORT_Y = 402, IMPORT_HEIGHT = 54;
    private const string MOBILE_EXPORT = "Mobile Export", EXPORT_NOTE = "Choose a target, then confirm to select a file.";
    private const string DISC_EXPORT_NOTE = "Mobile Export requires a WUX and both keys.";
    private const string SOURCE_NOTE = "Choose a WUX, WUA or Loadiine folder.";
    private const string IMPORT_GAME = "RISE OF LYRIC", FILE_LABEL = "Choose File", PASTE_LABEL = "Paste Key";
    private const string FOLDER_LABEL = "Choose Folder", SOURCE_TITLE = "Choose Game Source";
    private const string COMMON_TITLE = "Wii U Common Key", DISC_TITLE = "Disc Key";
    private const string FILE_INSTRUCTION = "Select a .wux, .wua or code/WiiULauncher.rpx file.";
    private const string FOLDER_HINT = "For Loadiine, choose the folder containing code, content and meta.";
    private const string SOURCE_HINT = "Use your own US copy. Only WUX requires keys.";
    private const string PASTE_HINT = "Only copy the key itself. Spaces and line breaks are OK.";
    private const string PRIVATE_HINT = "Pasted keys are saved locally. Keep your __work__ folder private.";
    private const string PASTE_MAC = "Cmd+V", PASTE_PC = "Ctrl+V";
    private const string KEY_INSTRUCTION = "Choose a 16-byte file or paste 32 hex digits ({0}).";
    private static readonly ImportChoice[] IMPORT_CHOICES = Enum.GetValues<ImportChoice>();
    internal ImportPrompt? Prompt { get; set; }
    internal ImportChoice ImportFocus { get; set; }
    internal string? ImportError { get; set; }

    private string _cardTitle = string.Empty;

    private void _CardSetup(int index, float center, float width, bool focus)
    {
        const int hintTop = 543, hintSize = 17;
        const string relink = "Relink ROM", moved = "Choose the same game and region to use your saves.";
        if (focus) _Text(center, hintTop, hintSize, Relink[index] ? moved : GameFiles.CARD_REQUIREMENTS, WHITE, width - TITLE_MARGIN);
        _Badge(index, center, Relink[index] ? relink : UNBOUND_LABEL, WHITE);
    }

    internal void MoveImport(bool forward)
    {
        if (Prompt == ImportPrompt.Card)
        {
            ImportFocus = ImportFocus == ImportChoice.File ? ImportChoice.Cancel : ImportChoice.File;
            return;
        }

        if (forward) ImportFocus = ImportFocus == ImportChoice.Cancel ? ImportChoice.File : ImportFocus + STEP;
        else ImportFocus = ImportFocus == ImportChoice.File ? ImportChoice.Cancel : ImportFocus - STEP;
    }

    internal void CardError(Game game, Exception error)
    {
        const string incomplete = "Incomplete image. Choose a complete copy.";
        const string unreadable = "Cannot open this image. Check the file and permissions.";
        OpenPrompt(ImportPrompt.Card);
        _cardTitle = game.Name;
        ImportError = error switch
        {
            InvalidDataException or InvalidOperationException => error.Message,
            EndOfStreamException => incomplete,
            _ => unreadable
        };
    }

    internal void OpenPrompt(ImportPrompt prompt)
    {
        Prompt = prompt;
        ImportFocus = ImportChoice.File;
        ImportError = null;
    }

    internal ImportChoice? ImportAt(float x, float y)
    {
        var (px, py) = _layout.Pointer(x, y, false);
        if (Prompt == ImportPrompt.Card) return _DialogAt(px, py) switch
        {
            true => ImportChoice.File, false => ImportChoice.Cancel, _ => null
        };

        if (py < IMPORT_Y || py >= IMPORT_Y + IMPORT_HEIGHT) return null;

        var offset = px - IMPORT_LEFT;
        if (offset < ORIGIN || offset >= IMPORT_STEP * IMPORT_CHOICES.Length || offset % IMPORT_STEP >= IMPORT_WIDTH) return null;

        return IMPORT_CHOICES[(int)(offset / IMPORT_STEP)];
    }

    private void _DrawImport(ImportPrompt prompt)
    {
        if (prompt == ImportPrompt.Card)
        {
            const string retry = "Choose Again";
            _Dialog(_cardTitle, ImportError!, GameFiles.CARD_REQUIREMENTS, retry, CANCEL_LABEL, ImportFocus == ImportChoice.File);
            return;
        }

        const int center = WIDTH / HALVES, left = 240, top = 166, width = WIDTH - left * HALVES;
        const int height = 388, line = 5, inset = 20, label = 21, caption = 18;
        const int gameY = 204, titleY = 243, titleSize = 43, instructionY = 319, hintY = 357;
        const int buttonInset = 16, privacyY = 496;
        const byte shade = 192, idle = 24;
        SDL_SetRenderViewport(_r, null);
        _Box(ORIGIN, ORIGIN, _layout.Width, _layout.Height, ORIGIN, shade);
        _Viewport(_layout.Left, _layout.Top);
        _Box(left, top, width, height, INK);
        _Box(left, top, width, line, LYRIC_COLOR);
        var source = prompt == ImportPrompt.Source;
        var title = prompt switch
        {
            ImportPrompt.Source => SOURCE_TITLE, ImportPrompt.DiscKey => DISC_TITLE, _ => COMMON_TITLE
        };
        _Text(center, gameY, caption, IMPORT_GAME, LYRIC_COLOR, width, Face.ExtraBold);
        _Text(center, titleY, titleSize, title, PAPER, width, Face.BlackItalic);
        var paste = OperatingSystem.IsMacOS() ? PASTE_MAC : PASTE_PC;
        var instruction = source ? FILE_INSTRUCTION : string.Format(KEY_INSTRUCTION, paste);
        _Text(center, instructionY, label, instruction, WHITE, width - inset);
        _Text(center, hintY, caption, ImportError ?? (source ? FOLDER_HINT : PASTE_HINT),
            ImportError == null ? QUIET : LYRIC_COLOR, width - inset);
        var alternate = source ? FOLDER_LABEL : PASTE_LABEL;
        Array.ForEach(IMPORT_CHOICES, choice =>
        {
            var x = IMPORT_LEFT + (int)choice * IMPORT_STEP;
            var active = ImportFocus == choice;
            var text = choice switch { ImportChoice.File => FILE_LABEL, ImportChoice.Alternate => alternate, _ => CANCEL_LABEL };
            if (active) _Brush(x, IMPORT_Y, IMPORT_WIDTH, IMPORT_HEIGHT, LYRIC_COLOR);
            else _Box(x, IMPORT_Y, IMPORT_WIDTH, IMPORT_HEIGHT, WHITE, idle);
            _Text(x + IMPORT_WIDTH / HALVES, IMPORT_Y + buttonInset, label, text, active ? INK : WHITE, IMPORT_WIDTH - inset, Face.ExtraBold);
        });
        _Text(center, privacyY, caption, source ? SOURCE_HINT : PRIVATE_HINT, QUIET, width - inset);
    }
}
