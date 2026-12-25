using SDL;
using static SDL.SDL3;

namespace Boom;

internal static unsafe class DisplayList
{
    private const int FIRST = 1;

    internal static SDL_DisplayID[] Read()
    {
        int count;
        var displays = SDL_GetDisplays(&count);
        if (displays == null) return [];

        try { return new ReadOnlySpan<SDL_DisplayID>(displays, count).ToArray(); }
        finally { SDL_free(displays); }
    }

    internal static int Number(SDL_DisplayID[] ids, SDL_DisplayID id) => Array.IndexOf(ids, id) + FIRST;

    internal static SDL_DisplayID Id(SDL_DisplayID[] ids, int number) =>
        number >= FIRST && number <= ids.Length ? ids[number - FIRST] : default;

    internal static bool Center(SDL_Window* window, SDL_DisplayID target)
    {
        if (SDL_GetDisplayForWindow(window) == target) return true;

        var centered = SDL_WINDOWPOS_CENTERED_DISPLAY(target);
        SDL_SetWindowPosition(window, centered, centered);
        SDL_SyncWindow(window);
        return SDL_GetDisplayForWindow(window) == target;
    }
}
