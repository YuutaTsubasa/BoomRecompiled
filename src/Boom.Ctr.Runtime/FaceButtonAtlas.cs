using Boom.Launcher;
using static SDL.SDL_GamepadButton;

namespace Boom.Ctr;

internal sealed class FaceButtonAtlas(int x, int a, int b, int yButton)
{
    private readonly ref struct ButtonRows(Span<uint> pixels, int size, int x, int a, int b, int yButton) : IPixelVisitor
    {
        private readonly Span<uint> _pixels = pixels;
        public void Visit(int y)
        {
            const int columns = 4;
            Span<uint> source = stackalloc uint[columns * LARGE_SIZE];
            var row = _pixels.Slice((LAST - y) * SIDE, columns * size);
            row.CopyTo(source);
            source.Slice(x * size, size).CopyTo(row);
            source.Slice(a * size, size).CopyTo(row[size..]);
            source.Slice(b * size, size).CopyTo(row[(THIRD * size)..]);
            source.Slice(yButton * size, size).CopyTo(row[(FOURTH * size)..]);
        }
    }

    private const int FIRST = 0, SECOND = 1, THIRD = 2, FOURTH = 3;
    private const int SIDE = 256, LAST = SIDE - 1, ETC1 = 12;
    private const int LARGE_TOP = 38, LARGE_SIZE = 38, SMALL_TOP = 170, SMALL_SIZE = 30;
    private const ulong CRYSTAL = 0xB3F5ED19F7E270BF, FIRE = 0x3B34E4D91F0CD12B;
    private static readonly FaceButtonAtlas NATIVE = new(FIRST, SECOND, THIRD, FOURTH);
    internal static volatile FaceButtonAtlas Current = NATIVE;

    internal static bool Candidate(uint format, int width, int height) =>
        format == ETC1 && width == SIDE && height == SIDE;
    internal static bool Known(ulong hash) => hash is CRYSTAL or FIRE;

    internal static PromptStyle LoadChoice(string? controls)
    {
        var directory = Path.GetDirectoryName(controls);
        if (string.IsNullOrEmpty(directory)) return PromptStyle.Auto;

        try
        {
            var path = Path.Combine(directory, ButtonPrompts.SETTING);
            return File.Exists(path) && Enum.TryParse<PromptStyle>(File.ReadAllText(path).Trim(), out var style)
                && Enum.IsDefined(style) ? style : PromptStyle.Auto;
        }
        catch (IOException) { return PromptStyle.Auto; }
        catch (UnauthorizedAccessException) { return PromptStyle.Auto; }
    }

    internal static FaceButtonAtlas Resolve(PromptStyle style, ControlMap controls)
    {
        if (style != PromptStyle.Xbox) return NATIVE;

        int Column(ControlId action, int fallback) => controls.Pad(action) switch
        {
            SDL_GAMEPAD_BUTTON_WEST => FIRST,
            SDL_GAMEPAD_BUTTON_SOUTH => SECOND,
            SDL_GAMEPAD_BUTTON_EAST => THIRD,
            SDL_GAMEPAD_BUTTON_NORTH => FOURTH,
            _ => fallback
        };

        return new(Column(ControlId.X, FIRST), Column(ControlId.A, SECOND),
            Column(ControlId.B, THIRD), Column(ControlId.Y, FOURTH));
    }

    internal void Apply(Span<uint> pixels)
    {
        if (this == NATIVE) return;

        _Replace(pixels, LARGE_TOP, LARGE_SIZE);
        _Replace(pixels, SMALL_TOP, SMALL_SIZE);
    }

    private void _Replace(Span<uint> pixels, int top, int size)
    {
        var rows = new ButtonRows(pixels, size, x, a, b, yButton);
        PixelTraversal.Apply(ref rows, top, size);
    }
}
