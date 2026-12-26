using SDL;
using static SDL.SDL3;

namespace Boom.Launcher;

internal enum KeyChoice { File, Paste, Cancel }

internal sealed unsafe partial class Picker
{
    private const int KEY_LEFT_EDGE = 282, KEY_WIDTH = 224, KEY_STEP = 246, KEY_ROW_Y = 402, KEY_ROW_HEIGHT = 54;
    private const string KEY_GAME = "RISE OF LYRIC", FILE_LABEL = "Choose File", PASTE_LABEL = "Paste Key";
    private const string PASTE_HINT = "Only copy the key itself. Spaces and line breaks are OK.";
    private const string PRIVATE_HINT = "Pasted keys are saved locally. Keep your __work__ folder private.";
    private const string PASTE_MAC = "Cmd+V", PASTE_PC = "Ctrl+V";
    private const string KEY_INSTRUCTION = "Choose a 16-byte file or paste 32 hex digits ({0}).";
    private static readonly KeyChoice[] KEY_CHOICES = Enum.GetValues<KeyChoice>();
    internal string? KeyTitle { get; set; }
    internal KeyChoice FocusKey { get; set; }
    internal string? KeyError { get; set; }

    internal KeyChoice? KeyAt(float x, float y)
    {
        var (px, py) = _layout.Pointer(x, y, false);
        if (py < KEY_ROW_Y || py >= KEY_ROW_Y + KEY_ROW_HEIGHT) return null;

        var offset = px - KEY_LEFT_EDGE;
        if (offset < ORIGIN || offset >= KEY_STEP * KEY_CHOICES.Length || offset % KEY_STEP >= KEY_WIDTH) return null;

        return KEY_CHOICES[(int)(offset / KEY_STEP)];
    }

    private void _DrawKeys(string title)
    {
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
        _Text(center, gameY, caption, KEY_GAME, LYRIC_COLOR, width, Face.ExtraBold);
        _Text(center, titleY, titleSize, title, PAPER, width, Face.BlackItalic);
        var paste = OperatingSystem.IsMacOS() ? PASTE_MAC : PASTE_PC;
        _Text(center, instructionY, label, string.Format(KEY_INSTRUCTION, paste), WHITE, width - inset);
        _Text(center, hintY, caption, KeyError ?? PASTE_HINT,
            KeyError == null ? QUIET : LYRIC_COLOR, width - inset);
        Array.ForEach(KEY_CHOICES, choice =>
        {
            var x = KEY_LEFT_EDGE + (int)choice * KEY_STEP;
            var active = FocusKey == choice;
            var text = choice switch { KeyChoice.File => FILE_LABEL, KeyChoice.Paste => PASTE_LABEL, _ => CANCEL_LABEL };
            if (active) _Brush(x, KEY_ROW_Y, KEY_WIDTH, KEY_ROW_HEIGHT, LYRIC_COLOR);
            else _Box(x, KEY_ROW_Y, KEY_WIDTH, KEY_ROW_HEIGHT, WHITE, idle);
            _Text(x + KEY_WIDTH / HALVES, KEY_ROW_Y + buttonInset, label, text, active ? INK : WHITE, KEY_WIDTH - inset, Face.ExtraBold);
        });
        _Text(center, privacyY, caption, PRIVATE_HINT, QUIET, width - inset);
    }
}
