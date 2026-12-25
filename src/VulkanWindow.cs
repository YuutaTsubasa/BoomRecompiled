using SDL;
using static SDL.SDL3;

namespace Boom;

internal static unsafe class VulkanWindow
{
    private const string MOLTEN_VK_LIBRARY = "/opt/homebrew/opt/molten-vk/lib/libMoltenVK.dylib";

    internal static SDL_Window* Create(string title, int width, int height, SDL_WindowFlags flags)
    {
        if (!OperatingSystem.IsMacOS()) return SDL_CreateWindow(title, width, height, flags);

        if (!SDL_Vulkan_LoadLibrary(MOLTEN_VK_LIBRARY)) return null;

        try { return SDL_CreateWindow(title, width, height, flags); }
        finally { SDL_Vulkan_UnloadLibrary(); }
    }
}
