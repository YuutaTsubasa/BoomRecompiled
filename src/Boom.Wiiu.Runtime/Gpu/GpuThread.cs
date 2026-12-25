using static BitHelper;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using SDL;
using static SDL.SDL3;

namespace Boom.Wiiu.Gpu;

internal static unsafe class GpuThread
{
    private sealed class Work
    {
        public Action? Action;
        public readonly ManualResetEventSlim Done = new(false);
    }
    private const string THREAD_NAME = "GPU";
    private const int NO_VSYNC = 0;
    private const string INIT_FAILED = "[gpu] could not start graphics: {0}";
    private const string WORK_FAILED = "[gpu] {0}: {1}\n{2}";

    private static readonly BlockingCollection<Work> QUEUE = new();
    private static readonly ManualResetEventSlim READY = new(false);
    private static Thread? _thread;
    [ThreadStatic] private static Work? _work;
    public static SDL_Window* Window;
    public static SDL_GLContextState* Context;
    public static volatile bool Failed;

    public static bool Headless;

    public static void Start(SDL_Window* window, SDL_GLContextState* context, bool headless)
    {
        Window = window;
        Headless = headless;
        Context = context;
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

                SDL_GL_SetSwapInterval(NO_VSYNC);
                Gl.Load();
            }

            Renderer.Init();
            Vulkan.Check();
        }
        catch (Exception e)
        {
            Log.Write(string.Format(INIT_FAILED, e.Message));
            if (Vulkan.Requested) Threads.Exit(Display.DISPLAY_ERROR);
            Failed = true;
            READY.Set();
            return;
        }

        MENU.Done.Set();
        READY.Set();
        QUEUE.GetConsumingEnumerable().All(w =>
        {
            var t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            try { w.Action!(); }
            catch (Exception e) { Log.Write(string.Format(WORK_FAILED, e.GetType().Name, e.Message, e.StackTrace)); }

            if (Vulkan.Requested) _CheckVulkan();
            BusyTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
            w.Done.Set();
            return true;
        });
    }

    private static readonly Work MENU = new() { Action = Renderer.Redraw };
    internal static void PostMenu()
    {
        if (!READY.IsSet || Failed || !MENU.Done.IsSet) return;

        MENU.Done.Reset();
        _QueueWork(MENU);
    }

    private static void _CheckVulkan()
    {
        try { Vulkan.Check(); }
        catch (InvalidOperationException e)
        {
            Log.Write(string.Format(WORK_FAILED, e.GetType().Name, e.Message, e.StackTrace));
            Failed = true;
            Threads.Exit(Display.DISPLAY_ERROR);
        }
    }

    public static bool StopVulkan()
    {
        const int pollMs = 4;
        lock (QUEUE) QUEUE.CompleteAdding();
        var thread = _thread;
        if (thread == null) return true;

        var stopped = false;
        EventPump.RunUntil(() =>
        {
            if (thread.Join(pollMs)) return stopped = true;

            SDL_PumpEvents();
            return MenuStartup.Waiting && MenuStartup.PausedTicks > 0;
        });
        return stopped;
    }

    private static bool _QueueWork(Work work)
    {
        if (!Vulkan.Requested)
        {
            QUEUE.Add(work);
            return true;
        }

        lock (QUEUE)
        {
            if (QUEUE.IsAddingCompleted) return false;

            QUEUE.Add(work);
            return true;
        }
    }

    public static void Invoke(Action action)
    {
        READY.Wait();
        if (Failed) return;

        if (Thread.CurrentThread == _thread) { action(); return; }

        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        var w = _work ??= new Work();
        w.Action = action;
        w.Done.Reset();
        if (_QueueWork(w)) w.Done.Wait();
        w.Action = null;
        Interlocked.Increment(ref Calls);
        Interlocked.Add(ref WaitTicks, System.Diagnostics.Stopwatch.GetTimestamp() - start);
    }

    public static long Calls, WaitTicks, BusyTicks;
}
