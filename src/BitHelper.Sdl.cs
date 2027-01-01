using SDL;

internal static partial class BitHelper
{
    private const int RED_SHIFT = 16, GREEN_SHIFT = 8;
    internal static byte Red(uint rgb) => (byte)Extract(rgb, RED_SHIFT, byte.MaxValue);
    internal static byte Green(uint rgb) => (byte)Extract(rgb, GREEN_SHIFT, byte.MaxValue);

    internal static SDL_InitFlags Combine(SDL_InitFlags left, SDL_InitFlags right) => left | right;

    internal static SDL_WindowFlags Combine(SDL_WindowFlags left, SDL_WindowFlags right) => left | right;
}
