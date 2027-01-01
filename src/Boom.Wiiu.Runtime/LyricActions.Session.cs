using static Boom.Launcher.LyricEvents;

namespace Boom.Wiiu;

internal sealed partial class LyricActions
{
    internal LyricActions() : this(Earn, Bounce, () => ChefComplete, () => TownRepaired) { }

    internal unsafe void TrackFocus(SDL.SDL_Window* window, bool waiting, bool headless, bool foreground) =>
        Focused = !waiting && !headless && (MenuStartup.Embedded ? foreground : SDL.SDL3.SDL_GetKeyboardFocus() == window);
}
