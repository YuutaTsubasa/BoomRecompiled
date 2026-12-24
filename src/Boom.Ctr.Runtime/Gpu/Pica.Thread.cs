using System.Collections.Concurrent;
using Boom.Wiiu.Gpu;
using SDL;
using static SDL.SDL3;

namespace Boom.Ctr.Gpu;

internal static unsafe class GpuThread
{
    private sealed class Work
    {
        public Action? Action;
        public readonly ManualResetEventSlim Done = new(false);
    }

    private const int SWAP_IMMEDIATE = 0, QUEUED = 1, IDLE = 0;

    private const string THREAD_NAME = "GPU";
    private const string START_ERROR = "[gpu] could not start OpenGL: {0}";
    private const string TASK_ERROR = "[gpu] {0}: {1}\n{2}";

    private static readonly BlockingCollection<Work?> QUEUE = new();
    private static readonly ManualResetEventSlim READY = new(false);
    public static bool Initialized => READY.IsSet;
    private static Thread? _thread;
    [ThreadStatic] private static Work? _work;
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
            if (!SDL_GL_MakeCurrent(Window, Context)) throw new InvalidOperationException($"SDL_GL_MakeCurrent: {SDL_GetError()}");

            SDL_GL_SetSwapInterval(SWAP_IMMEDIATE);
            Gl.Load();
            Pica.Init();
        }
        catch (Exception e)
        {
            Runtime.Log(string.Format(START_ERROR, e.Message));
            Failed = true;
            READY.Set();
            return;
        }

        READY.Set();
        QUEUE.GetConsumingEnumerable().All(_Dispatch);
    }

    private static bool _Dispatch(Work? w)
    {
        if (w is null) { Pica.PresentNow(); return true; }

        try { w.Action!(); }
        catch (Exception e) { Runtime.Log(string.Format(TASK_ERROR, e.GetType().Name, e.Message, e.StackTrace)); }

        w.Done.Set();
        return true;
    }

    public static void Invoke(Action action)
    {
        READY.Wait();
        if (Failed) return;

        if (Thread.CurrentThread == _thread) { action(); return; }

        var w = _work ??= new Work();
        w.Action = action;
        w.Done.Reset();
        QUEUE.Add(w);
        w.Done.Wait();
        w.Action = null;
    }

    private static int _presentQueued;

    public static void PostPresent()
    {
        if (!READY.IsSet || Failed) return;

        if (Interlocked.Exchange(ref _presentQueued, QUEUED) != 0) return;

        QUEUE.Add(null);
    }

    public static void PresentDone() => Volatile.Write(ref _presentQueued, IDLE);
}
