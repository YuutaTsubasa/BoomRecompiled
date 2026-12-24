using SDL;

internal static partial class BitHelper
{
    internal static SDL_InitFlags Combine(SDL_InitFlags left, SDL_InitFlags right) => left | right;

    internal static SDL_WindowFlags Combine(SDL_WindowFlags left, SDL_WindowFlags right) => left | right;
}
