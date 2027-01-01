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
        public List<Action>? Commands;
        public readonly ManualResetEventSlim Done = new(false);
    }
    private const string THREAD_NAME = "GPU";
    private const int NO_VSYNC = 0;
    private const string INIT_FAILED = "[gpu] could not start graphics: {0}";
    private const string WORK_FAILED = "[gpu] {0}: {1}\n{2}";

    private static readonly bool INLINE_RENDER_WORK = OperatingSystem.IsWindows() && Vulkan.Requested;
    private static readonly DrawDispatch RENDER = new(_Execute);
    private static readonly BlockingCollection<Work> QUEUE = new();
    private const int MAX_BATCH_PROCESSORS = 2;
    internal static readonly bool BATCH_COMMANDS = OperatingSystem.IsLinux() && !OperatingSystem.IsAndroid() &&
        !Vulkan.Requested && Environment.ProcessorCount <= MAX_BATCH_PROCESSORS;
    private static readonly GlCommandBatch<Work> BATCH = new((work, pending) =>
    {
        work.Commands = pending;
        QUEUE.Add(work);
    });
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

        READY.Set();
        FramePacer.Consume(QUEUE, _Dispatch, Headless ? null : _Tick);
        RENDER.Stop();
    }

    private static bool _Dispatch(Work work)
    {
        if (BATCH_COMMANDS)
        {
            work.Commands?.ForEach(_Execute);
            work.Commands = null;
            _Execute(work.Action!);
            BATCH.Complete();
        }
        else if (INLINE_RENDER_WORK) RENDER.Dispatch(work.Action!);
        else _Execute(work.Action!);
        work.Done.Set();
        return true;
    }

    private static void _Execute(Action action)
    {
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        try { action(); }
        catch (Exception e) { Log.Write(string.Format(WORK_FAILED, e.GetType().Name, e.Message, e.StackTrace)); }

        if (Vulkan.Requested) _CheckVulkan();
        Interlocked.Add(ref BusyTicks, System.Diagnostics.Stopwatch.GetTimestamp() - start);
    }

    private static void _Tick()
    {
        if (INLINE_RENDER_WORK) RENDER.Tick(Vulkan.Tick);
        else if (Vulkan.Requested) Vulkan.Tick();
        else GlInterpolation.Tick(Window, Context);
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
            if (BATCH_COMMANDS) BATCH.Submit(work);
            else QUEUE.Add(work);
            return true;
        }

        lock (QUEUE)
        {
            if (QUEUE.IsAddingCompleted) return false;

            if (INLINE_RENDER_WORK) RENDER.Queued();

            QUEUE.Add(work);
            return true;
        }
    }

    internal static bool RecordingEnabled => BATCH_COMMANDS && READY.IsSet && !Failed && Thread.CurrentThread != _thread;

    internal static bool TryRecordDraw(Func<int, Action?> capture) => RecordingEnabled && BATCH.TryRecord(capture);

    internal static void Invalidate(Action command)
    {
        if (RecordingEnabled && BATCH.TryAppend(command)) return;

        DrawOrInvalidate(command);
    }

    internal static void FlushCommands()
    {
        if (!BATCH_COMMANDS || !BATCH.NeedsFlush) return;

        Invoke(static () => { });
    }

    public static void DrawOrInvalidate(Action action) => _Invoke(action, INLINE_RENDER_WORK);

    public static void Invoke(Action action) => _Invoke(action, false);

    private static void _Invoke(Action action, bool allowInline)
    {
        READY.Wait();
        if (Failed) return;

        if (Thread.CurrentThread == _thread) { action(); return; }

        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        if (!allowInline || QUEUE.IsAddingCompleted || !RENDER.TryExecute(action)) _EnqueueAndWait(action);
        Interlocked.Increment(ref Calls);
        Interlocked.Add(ref WaitTicks, System.Diagnostics.Stopwatch.GetTimestamp() - start);
    }

    private static void _EnqueueAndWait(Action action)
    {
        var work = _work ??= new Work();
        work.Action = action;
        work.Done.Reset();
        if (_QueueWork(work)) work.Done.Wait();
        work.Action = null;
    }

    public static long Calls, WaitTicks, BusyTicks;
}
