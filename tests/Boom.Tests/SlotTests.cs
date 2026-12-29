using Boom.Formats.Wiiu;
using Boom.Launcher;
using Boom.Wiiu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class SlotTests
{
    private const uint STACK = Runtime.DEFAULT_HEAP_START, PAGE = 65536, SLOT = STACK + 256, HEAP = STACK + 512;
    private const uint FIELD = STACK + 1024, TEXT = STACK + 1536, STRING_OFFSET = 8, STRING_TYPE = 7;
    private const uint RETURN = 60, SCORE = 2, FLOAT = 6, STATUS = 24, ACTIVE = 1;
    private const uint ARRAY_RETURN = 180, SLOT_RETURN = 260, DRAW_RETURN = 244;
    private const uint ORIGINAL = 0xEC, LOCAL_X = 0x4C, LOCAL_Y = 0x58, SCALE = 16, X = 24;
    private const float SCORE_X = -892f, SCORE_Y = 5088f, HALF = .5f, START = 0, CENTER = 380;
    private const string SAVE = "game_01.sav", VALUE = " 100.00", LABEL = " 100.00%", OTHER = " 99.95%";
    private static readonly RplSymbol[] SYMBOLS =
    [
        new("Helper_Set_SlotData__FP10IUIElement", STACK, 328, 0, 0),
        new("SetArray__15CFlashUIElementFPC16SUIParameterDescRC12SUIArgumentsPC16SUIMovieClipDesc", STACK, 220, 0, 0),
        new("SetElement__20CFlashVariableObjectFUiRC14SFlashVarValue", STACK, 152, 0, 0),
        new("Display__20GFxEditTextCharacterFR17GFxDisplayContext", STACK, 2208, 0, 0)
    ];

    internal static void Display(byte[] data)
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(dir.FullName, LyricProgress.SETTING);
            string[] args = [LyricProgress.OPTION, path];
            Equal(null, SlotCompletion.Create([], args));
            Equal(null, SlotCompletion.Create(SYMBOLS, []));
            var hook = SlotCompletion.Create(SYMBOLS, args)!;
            Equal(STACK + DRAW_RETURN, hook.DrawReturn);
            File.WriteAllBytes(Path.Combine(dir.FullName, SAVE), data);
            M.Initialize();
            M.Map(STACK, PAGE);
            var c = new Cpu { r1 = STACK, r4 = SCORE, r5 = SLOT, r29 = FIELD, lr = STACK + ARRAY_RETURN };
            M.W32(STACK + RETURN, STACK + SLOT_RETURN);
            M.W32(SLOT, FLOAT);
            M.W32(SLOT - STATUS, ACTIVE);
            hook.Format(c, dir.FullName, _ => HEAP);
            Equal(SLOT, c.r5);
            File.WriteAllText(path, bool.TrueString);
            hook.Format(c, dir.FullName, _ => HEAP);
            Equal(HEAP, c.r5);
            Equal(STRING_TYPE, M.R32(HEAP));
            Equal(VALUE, M.ReadCString(M.R32(HEAP + STRING_OFFSET)));
            _Layout(hook, c);
        }
        finally { dir.Delete(true); }
    }

    private static void _Layout(SlotCompletion hook, Cpu c)
    {
        M.WF32(FIELD + LOCAL_X, SCORE_X);
        M.WF32(FIELD + LOCAL_Y, SCORE_Y);
        M.W32(FIELD + ORIGINAL, TEXT);
        M.WF32(STACK + SCALE, HALF);
        M.WF32(STACK + X, START);
        M.WriteCString(TEXT + STRING_OFFSET, OTHER);
        hook.Center(c);
        Equal((double)START, M.RF32(STACK + X));
        M.WriteCString(TEXT + STRING_OFFSET, LABEL);
        hook.Center(c);
        Equal((double)CENTER, M.RF32(STACK + X));
        Equal((double)SCORE_X, M.RF32(FIELD + LOCAL_X));
    }
}
