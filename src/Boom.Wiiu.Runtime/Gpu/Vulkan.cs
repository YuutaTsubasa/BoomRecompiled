using SDL;
using System.Runtime.InteropServices;
using static SDL.SDL3;

namespace Boom.Wiiu.Gpu;

internal static unsafe partial class Vulkan
{
    private const string OPTION = "--vulkan-wiiu", DLL = "boom_gx2.dll", SO = "libboom_gx2.so";
    private const string FRAMEWORK = "BoomGx2";
    private const string DYLIB = "libboom_gx2.dylib";
    private const string INSTANCE = "boomInstance", DEVICE = "boomDevice", ERROR = "boomError", CLOSE = "boomClose";
    private const string RESIZE = "boomResize", PRESENT = "boomPresent";
    internal static bool Requested { get; } = OperatingSystem.IsIOS() || OperatingSystem.IsAndroid() ||
        (OperatingSystem.IsMacOS() && RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
        || Environment.GetCommandLineArgs().Contains(OPTION);
    private static nint _library;
    private static delegate* unmanaged<nint> _error;
    private static delegate* unmanaged<void> _close, _present;
    private static delegate* unmanaged<int, int, void> _resize;

    internal static void Open(SDL_Window* window)
    {
        var module = OperatingSystem.IsMacOS()
            ? DYLIB
            : OperatingSystem.IsWindows()
                ? DLL
                : SO;
        _library = VulkanWindow.Load(module, FRAMEWORK);
        try
        {
            nint Bind(string name) => NativeLibrary.GetExport(_library, name);
            _close = (delegate* unmanaged<void>)Bind(CLOSE);
            _error = (delegate* unmanaged<nint>)Bind(ERROR);
            _present = (delegate* unmanaged<void>)Bind(PRESENT);
            _resize = (delegate* unmanaged<int, int, void>)Bind(RESIZE);
            Gl.LoadVulkan(_library);
            if (OperatingSystem.IsIOS())
            {
                VulkanWindow.OpenMetal(window, _library);
                Check();
                return;
            }

            var create = (delegate* unmanaged<uint, byte**, VkInstance_T**, void>)Bind(INSTANCE);
            var device = (delegate* unmanaged<VkSurfaceKHR_T*, void>)Bind(DEVICE);
            uint count;
            var extensions = SDL_Vulkan_GetInstanceExtensions(&count);
            if (extensions == null) throw new InvalidOperationException(SDL_GetError());

            VkInstance_T* instance;
            create(count, extensions, &instance);
            Check();
            VkSurfaceKHR_T* surface;
            if (!SDL_Vulkan_CreateSurface(window, instance, null, &surface)) throw new InvalidOperationException(SDL_GetError());

            device(surface);
            Check();
        }
        catch
        {
            Close();
            throw;
        }
    }

    internal static void Check()
    {
        if (!Requested) return;

        var message = _error();
        if (message != 0) throw new InvalidOperationException(Marshal.PtrToStringUTF8(message));
    }

    internal static void Resize(int width, int height)
    {
        _resize(width, height);
        Check();
    }

    internal static void Present()
    {
        _present();
        Check();
    }

    internal static void Close()
    {
        if (_close != null) _close();
        if (OperatingSystem.IsIOS()) VulkanWindow.CloseMetal();
        NativeLibrary.Free(_library);
    }
}
