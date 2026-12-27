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
    private const string ATTACH = "boomAttachWindow", SELECT = "boomSelectWindow";
    private static VkInstance_T* _instance;
    private static delegate* unmanaged<int, void> _select;
    private static volatile bool _attached;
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
            VulkanInterpolation.Bind(_library);
            if (OperatingSystem.IsIOS())
            {
                VulkanWindow.OpenMetal(window, _library);
                Check();
                _OpenPipelines();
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

            _instance = instance;
            device(surface);
            Check();
            _OpenPipelines();
        }
        catch
        {
            Close();
            throw;
        }
    }

    internal static bool AttachWindow(SDL_Window* window)
    {
        if (_attached) return true;

        if (!NativeLibrary.TryGetExport(_library, ATTACH, out var attach) ||
            !NativeLibrary.TryGetExport(_library, SELECT, out var select)) return false;

        VkSurfaceKHR_T* surface;
        if (!SDL_Vulkan_CreateSurface(window, _instance, null, &surface)) return false;

        if (((delegate* unmanaged<VkSurfaceKHR_T*, uint>)attach)(surface) == 0)
        {
            SDL_Vulkan_DestroySurface(_instance, surface, null);
            return false;
        }

        _select = (delegate* unmanaged<int, void>)select;
        _attached = true;
        return true;
    }

    internal static bool Attached => _attached;

    internal static void SelectWindow(bool secondary)
    {
        const int first = 0, second = 1;
        _select(secondary ? second : first);
        VulkanInterpolation.Select(secondary);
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

    internal static void Tick() => VulkanInterpolation.Tick();

    internal static void Present(int source = 0, bool game = true)
    {
        VulkanInterpolation.Present(source, game, _present);
        Check();
    }

    internal static void Close()
    {
        _attached = false;
        _ClosePipelines();
        if (_close != null) _close();
        if (OperatingSystem.IsIOS()) VulkanWindow.CloseMetal();
        NativeLibrary.Free(_library);
    }
}
