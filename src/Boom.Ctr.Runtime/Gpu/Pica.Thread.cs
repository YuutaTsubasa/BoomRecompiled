using Boom.Wiiu.Gpu;
using SDL;
using static SDL.SDL3;

namespace Boom.Ctr.Gpu;

internal static unsafe class GpuThread
{
    private const int SWAP_IMMEDIATE = 0;

    private const string THREAD_NAME = "GPU";
    private const string START_ERROR = "[gpu] could not start graphics: {0}";
    private const string TASK_ERROR = "[gpu] {0}: {1}\n{2}";

    private static readonly GpuQueue QUEUE = new(Pica.PresentNow, e => Runtime.Log(string.Format(TASK_ERROR, e.GetType().Name, e.Message, e.StackTrace)));
    private static readonly ManualResetEventSlim READY = new(false);
    public static bool Initialized => READY.IsSet;
    private static Thread? _thread;
    public static SDL_Window* Window;
    public static SDL_GLContextState* Context;
    public static bool Failed, Headless;

    public static void Start(SDL_Window* window, SDL_GLContextState* context, bool headless)
    {
        Window = window;
        Context = context;
        Headless = headless;
        _thread = new Thread(_Loop) { Name = THREAD_NAME, IsBackground = true };
        _thread.Start();
    }

    public static void StartWithout()
    {
        Failed = true;
        READY.Set();
    }

    private static void _Loop()
    {
        try
        {
            if (!Vulkan.Requested)
            {
                if (!SDL_GL_MakeCurrent(Window, Context)) throw new InvalidOperationException($"SDL_GL_MakeCurrent: {SDL_GetError()}");

                SDL_GL_SetSwapInterval(SWAP_IMMEDIATE);
                Gl.Load();
            }

            Pica.Init();
            Vulkan.Check();
        }
        catch (Exception e)
        {
            Runtime.Log(string.Format(START_ERROR, e.Message));
            if (!Vulkan.Requested) SDL_GL_MakeCurrent(Window, null);
            Failed = true;
            READY.Set();
            return;
        }

        READY.Set();
        try { QUEUE.Run(Headless || VideoOptions.TargetFps == 0 ? null : _Tick); }
        finally { if (!Vulkan.Requested) SDL_GL_MakeCurrent(Window, null); }
    }

    private static void _Tick()
    {
        if (Vulkan.Requested) Vulkan.Tick();
        else GlInterpolation.Tick(Window, Context);
    }

    public static void Stop()
    {
        const int pollMs = 4;
        QUEUE.Complete();
        var thread = _thread;
        if (thread == null) return;

        EventPump.RunUntil(() =>
        {
            if (thread.Join(pollMs)) return true;

            SDL_PumpEvents();
            return false;
        });
        if (Vulkan.Requested) Vulkan.Close();
        else SDL_GL_DestroyContext(Context);
    }

    public static void Invoke(Action action)
    {
        READY.Wait();
        if (Failed) return;

        QUEUE.Invoke(action);
    }

    public static void PostPresent()
    {
        if (!READY.IsSet || Failed) return;

        QUEUE.PostPresent();
    }
}
