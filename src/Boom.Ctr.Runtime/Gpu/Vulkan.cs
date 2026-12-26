using Boom.Wiiu.Gpu;
using SDL;
using System.Runtime.InteropServices;
using static SDL.SDL3;

namespace Boom.Ctr.Gpu;

internal static unsafe class Vulkan
{
    private const string OPTION = "--vulkan-3ds", DLL = "boom_vulkan.dll", SO = "libboom_vulkan.so";
    private const string FRAMEWORK = "BoomCtr";
    private const string DYLIB = "libboom_vulkan.dylib";
    private const string INSTANCE = "boomInstance", DEVICE = "boomDevice", ERROR = "boomError", CLOSE = "boomClose";
    private const string RESIZE = "boomResize", PRESENT = "boomPresent", LCD = "boomLcd";
    internal static bool Requested { get; } = OperatingSystem.IsIOS() || OperatingSystem.IsAndroid() ||
        (OperatingSystem.IsMacOS() && RuntimeInformation.ProcessArchitecture == Architecture.Arm64)
        || Environment.GetCommandLineArgs().Contains(OPTION);
    private static nint _library;
    private static delegate* unmanaged<nint> _error;
    private static delegate* unmanaged<void> _close, _present;
    private static delegate* unmanaged<int, int, void> _resize;
    private static delegate* unmanaged<uint, void> _lcd;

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
            _lcd = (delegate* unmanaged<uint, void>)Bind(LCD);
            Gl.LoadVulkan(_library);
            VulkanInterpolation.Bind(_library);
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
        VulkanInterpolation.Resize(width, height);
        Check();
    }

    internal static void Lcd(uint program) => _lcd(program);

    internal static void Tick() => VulkanInterpolation.Tick();

    internal static void Present(int source = 0)
    {
        if (!VulkanInterpolation.Capture(source)) _present();
        Check();
    }

    internal static void Close()
    {
        if (_close != null) _close();
        if (OperatingSystem.IsIOS()) VulkanWindow.CloseMetal();
        NativeLibrary.Free(_library);
    }
}
