using Boom.Formats.Wiiu;
using Boom.Launcher;
using System.Globalization;
using System.Text;

namespace Boom.Wiiu;

internal sealed class SlotCompletion
{
    private const string DISPLAY = "Display__20GFxEditTextCharacterFR17GFxDisplayContext";
    private const int DISPLAY_BYTES = 2208, DRAW_RETURN = 244;
    internal uint DrawReturn { get; }
    private const string SLOT_DATA = "Helper_Set_SlotData__FP10IUIElement";
    private const string ARRAY = "SetArray__15CFlashUIElementFPC16SUIParameterDescRC12SUIArgumentsPC16SUIMovieClipDesc";
    private const string ELEMENT = "SetElement__20CFlashVariableObjectFUiRC14SFlashVarValue";
    private const int SLOT_BYTES = 328, ARRAY_BYTES = 220, ELEMENT_BYTES = 152;
    internal const uint UNKNOWN = 0;
    private const uint STACK_BYTES = SAVED_RETURN + sizeof(uint);
    private const uint SLOT_RETURN = 260, ARRAY_RETURN = 180, SAVED_RETURN = 60;
    private const uint FIELDS = 3, SCORE = 2, FIRST_SLOT = 1, ACTIVE = 1;
    private const uint FLOAT = 6, STRING = 7, PAYLOAD = 8, VALUE_SIZE = 16, STATUS_DISTANCE = SCORE * VALUE_SIZE;
    private const int TEXT_SIZE = 16;
    private const uint RECORD_SIZE = VALUE_SIZE + TEXT_SIZE;
    private const string LABEL = " 0.00", SUFFIX = "%\0";
    private readonly uint _slotReturn, _arrayReturn;
    private readonly string _preference;
    private uint _labels;
    internal uint Element { get; }

    private SlotCompletion(uint slot, uint array, uint element, uint display, string preference)
    {
        _slotReturn = slot + SLOT_RETURN;
        _arrayReturn = array + ARRAY_RETURN;
        Element = element;
        DrawReturn = display + DRAW_RETURN;
        _preference = preference;
    }

    internal static SlotCompletion? Create(IReadOnlyList<RplSymbol> symbols, string[] args)
    {
        var option = Array.IndexOf(args, LyricProgress.OPTION);
        if (option < 0 || option + 1 >= args.Length) return null;

        uint Find(string name, int size) => symbols.FirstOrDefault(s => s.Name == name && s.Size == size).Value;
        uint slot = Find(SLOT_DATA, SLOT_BYTES), array = Find(ARRAY, ARRAY_BYTES), element = Find(ELEMENT, ELEMENT_BYTES);
        uint display = Find(DISPLAY, DISPLAY_BYTES);
        if (slot == 0 || array == 0 || element == 0 || display == 0) return null;

        return new(slot, array, element, display, args[option + 1]);
    }

    private bool _Enabled()
    {
        try { return File.Exists(_preference) && bool.TryParse(File.ReadAllText(_preference), out var enabled) && enabled; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private const uint ORIGINAL = 0xEC, TAG = 3, HEADER = 8;
    private const uint TRANSFORM = 0x10, TRANSLATION = 8, LOCAL_X = 0x4C, LOCAL_Y = 0x58;
    private const uint OBJECT_SIZE = ORIGINAL + sizeof(uint), FRAME_SIZE = TRANSFORM + TRANSLATION + sizeof(float);
    private const float SCORE_X = -892f, SCORE_Y = 5088f, CENTER_OFFSET = 760f, OPTICAL_OFFSET = 30f;
    private readonly byte[][] _scores = new byte[LyricProgress.FILE_COUNT][];

    internal void Center(Cpu c)
    {
        if (_labels == 0 || !M.IsMapped(c.r29, OBJECT_SIZE) ||
            M.RF32(c.r29 + LOCAL_X) != SCORE_X || M.RF32(c.r29 + LOCAL_Y) != SCORE_Y) return;

        uint ptr = BitHelper.Without(M.R32(c.r29 + ORIGINAL), TAG);
        if (!M.IsMapped(ptr, HEADER + TEXT_SIZE) || !M.IsMapped(c.r1, FRAME_SIZE)) return;

        if (!_Match(M.Span(ptr + HEADER, TEXT_SIZE), FIRST_RECORD)) return;

        uint matrix = c.r1 + TRANSFORM, x = matrix + TRANSLATION;
        M.WF32D(x, M.RF32(x) + (CENTER_OFFSET + OPTICAL_OFFSET) * M.RF32(matrix));
    }

    private const int FIRST_RECORD = 0;
    private bool _Match(ReadOnlySpan<byte> text, int index) =>
        index < _scores.Length && ((_scores[index] is { } label && text.StartsWith(label)) || _Match(text, index + 1));

    internal void Format(Cpu c, string saveRoot, Func<uint, uint> allocate)
    {
        if (c.lr != _arrayReturn || c.r4 >= FIELDS * LyricProgress.FILE_COUNT || c.r4 % FIELDS != SCORE) return;

        if (!M.IsMapped(c.r1, STACK_BYTES) || M.R32(c.r1 + SAVED_RETURN) != _slotReturn) return;

        if (c.r5 < STATUS_DISTANCE || !M.IsMapped(c.r5 - STATUS_DISTANCE, STATUS_DISTANCE + VALUE_SIZE) ||
            M.R32(c.r5) != FLOAT || M.R32(c.r5 - STATUS_DISTANCE + PAYLOAD) != ACTIVE || !_Enabled()) return;

        uint index = c.r4 / FIELDS;
        var progress = LyricProgress.Read(saveRoot, (int)(index + FIRST_SLOT));
        if (progress == null) return;

        if (_labels == 0) _labels = allocate(RECORD_SIZE * LyricProgress.FILE_COUNT);

        uint value = _labels + index * RECORD_SIZE, text = value + VALUE_SIZE;
        var buffer = M.Span(text, TEXT_SIZE);
        buffer.Clear();
        var label = progress.AccuratePercentage.ToString(LABEL, CultureInfo.InvariantCulture);
        Encoding.ASCII.GetBytes(label, buffer);
        _scores[index] = Encoding.ASCII.GetBytes(label + SUFFIX);
        M.W32(value, STRING);
        M.W32(value + PAYLOAD, text);
        c.r5 = value;
    }
}
