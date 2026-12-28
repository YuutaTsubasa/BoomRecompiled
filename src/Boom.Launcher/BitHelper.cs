using System.IO.Pipes;
using SDL;

namespace Boom.Launcher;

internal static class BitHelper
{
    internal static uint Xor(uint left, uint right) => left ^ right;
    internal static uint Mask(uint value, uint mask) => value & mask;
    internal static PipeOptions Combine(PipeOptions left, PipeOptions right) => left | right;

    private const int RED_SHIFT = 16, GREEN_SHIFT = 8;

    public static byte Red(uint rgb) => (byte)(rgb >> RED_SHIFT);
    public static byte Green(uint rgb) => (byte)(rgb >> GREEN_SHIFT);

    public static SDL_InitFlags PickerDevices() =>
        SDL_InitFlags.SDL_INIT_VIDEO | SDL_InitFlags.SDL_INIT_GAMEPAD;

    public static SDL_WindowFlags PickerWindow(bool hidden) =>
        hidden
            ? SDL_WindowFlags.SDL_WINDOW_RESIZABLE | SDL_WindowFlags.SDL_WINDOW_HIDDEN
            : MobileHost.Active
                ? SDL_WindowFlags.SDL_WINDOW_FULLSCREEN
                : SDL_WindowFlags.SDL_WINDOW_RESIZABLE;
}
