using SDL;
using System.Runtime.InteropServices;
using static SDL.SDL3;

namespace Boom;

internal static unsafe class VulkanWindow
{
    private const string MOLTEN_VK_LIBRARY = "/opt/homebrew/opt/molten-vk/lib/libMoltenVK.dylib";

    private const string FRAMEWORKS = "Frameworks", SUFFIX = ".framework", METAL = "boomMetal";
    private const string BUNDLE = "Vulkan", SHADERC = "shaderc_shared.dll";
    private const string MOLTEN = "libMoltenVK.dylib";
    private static nint _metalView;

    private static string _MacLibrary(string name, string fallback)
    {
        var path = Path.Combine(AppContext.BaseDirectory, BUNDLE, name);
        return File.Exists(path) ? path : fallback;
    }

    internal static nint Load(string module, string framework)
    {
        if (OperatingSystem.IsAndroid()) return NativeLibrary.Load(module);

        if (OperatingSystem.IsMacOS())
            return NativeLibrary.Load(_MacLibrary(module, Path.Combine(AppContext.BaseDirectory, module)));

        if (OperatingSystem.IsWindows())
        {
            var dir = Path.Combine(AppContext.BaseDirectory, BUNDLE);
            var path = Path.Combine(dir, module);
            if (File.Exists(path))
            {
                var dependency = NativeLibrary.Load(Path.Combine(dir, SHADERC));
                try { return NativeLibrary.Load(path); }
                finally { NativeLibrary.Free(dependency); }
            }
        }

        if (OperatingSystem.IsIOS()) module = Path.Combine(FRAMEWORKS, framework + SUFFIX, framework);

        return NativeLibrary.Load(Path.Combine(AppContext.BaseDirectory, module));
    }

    internal static void OpenMetal(SDL_Window* window, nint library)
    {
        _metalView = SDL_Metal_CreateView(window);
        if (_metalView == 0) throw new InvalidOperationException(SDL_GetError());

        var layer = SDL_Metal_GetLayer(_metalView);
        if (layer == 0) throw new InvalidOperationException(SDL_GetError());

        var open = (delegate* unmanaged<nint, void>)NativeLibrary.GetExport(library, METAL);
        open(layer);
    }

    internal static void CloseMetal()
    {
        if (_metalView == 0) return;

        SDL_Metal_DestroyView(_metalView);
        _metalView = nint.Zero;
    }

    internal static SDL_Window* Create(string title, int width, int height, SDL_WindowFlags flags)
    {
        if (OperatingSystem.IsIOS())
        {
            var metal = BitHelper.Combine(SDL_WindowFlags.SDL_WINDOW_METAL, SDL_WindowFlags.SDL_WINDOW_FULLSCREEN);
            if (flags.HasFlag(SDL_WindowFlags.SDL_WINDOW_HIDDEN)) metal = BitHelper.Combine(metal, SDL_WindowFlags.SDL_WINDOW_HIDDEN);
            return SDL_CreateWindow(title, width, height, metal);
        }

        if (OperatingSystem.IsAndroid()) flags = BitHelper.Combine(flags, SDL_WindowFlags.SDL_WINDOW_FULLSCREEN);

        if (!OperatingSystem.IsMacOS()) return SDL_CreateWindow(title, width, height, flags);

        if (!SDL_Vulkan_LoadLibrary(_MacLibrary(MOLTEN, MOLTEN_VK_LIBRARY))) return null;

        try { return SDL_CreateWindow(title, width, height, flags); }
        finally { SDL_Vulkan_UnloadLibrary(); }
    }
}
