using Boom.Ctr;
using Boom.Launcher;
using static Boom.Tests.Check;
using static SDL.SDL_GamepadButton;

namespace Boom.Tests;

internal static class FaceButtonTests
{
    private const int SIDE = 256, LAST = SIDE - 1, LARGE = 38, SMALL = 30;
    private const int LARGE_TOP = 38, SMALL_TOP = 170, BUTTONS = 4;

    internal static void HandheldPrompts()
    {
        var game = ControlMap.Gameplay(false);
        var original = Enumerable.Range(0, SIDE * SIDE).Select(value => (uint)value).ToArray();
        void CheckLayout(PromptStyle style, int[] columns)
        {
            var pixels = original.ToArray();
            FaceButtonAtlas.Resolve(style, game).Apply(pixels);
            var expected = original.ToArray();
            void CheckRow(int top, int size) => Array.ForEach(Enumerable.Range(0, size).ToArray(), offset =>
            {
                var row = (LAST - top - offset) * SIDE;
                Array.ForEach(Enumerable.Range(0, BUTTONS).ToArray(), button => Array.Copy(original, row + columns[button] * size, expected, row + button * size, size));
            });
            CheckRow(LARGE_TOP, LARGE);
            CheckRow(SMALL_TOP, SMALL);
            Equal(true, pixels.SequenceEqual(expected));
        }

        const int x = 0, a = 1, b = 2, y = 3;
        CheckLayout(PromptStyle.Nintendo, [x, a, b, y]);
        CheckLayout(PromptStyle.PlayStation, [x, a, b, y]);
        CheckLayout(PromptStyle.Xbox, [y, b, a, x]);
        Equal(ControlId.B, game.Controller(SDL_GAMEPAD_BUTTON_SOUTH));
        game.Assign(ControlId.B, SDL_GAMEPAD_BUTTON_EAST);
        CheckLayout(PromptStyle.Xbox, [y, a, b, x]);
        const ulong unknown = 0;
        Equal(false, FaceButtonAtlas.Known(unknown));
    }
}
