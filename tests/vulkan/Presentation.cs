using Boom;
using Boom.Wiiu.Gpu;
using SDL;
using static SDL.SDL3;
#if !GX2
using Vulkan = Boom.Ctr.Gpu.Vulkan;
#endif

const string session = "Boom.GameArguments", layout = "SideBySide";
if (OperatingSystem.IsIOS() && (AppContext.GetData(session) is not string[] forwarded ||
    !args.SequenceEqual(forwarded) || !args.Contains(layout)))
    throw new InvalidOperationException("Missing iOS session options.");

if (!Vulkan.Requested) throw new InvalidOperationException("Select the native backend.");

if (!SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO)) throw new InvalidOperationException(SDL_GetError());

try { Present(); }
finally { SDL_Quit(); }

static unsafe void Present()
{
    const int width = 320, height = 180;
    const int doubleSize = 2;
    const string title = "Presentation test";
    var flags = BitHelper.Combine(SDL_WindowFlags.SDL_WINDOW_VULKAN, SDL_WindowFlags.SDL_WINDOW_HIDDEN);
    var window = VulkanWindow.Create(title, width, height, flags);
    if (window == null) throw new InvalidOperationException(SDL_GetError());

    SDL_Window* secondary = null;
    try
    {
        Vulkan.Open(window);
        try
        {
            Draw(width, height);
            Draw(width * doubleSize, height * doubleSize);
            if (VideoOptions.TargetFps != VideoOptions.NATIVE) ExercisePacer(width, height, null);
            var dual = !OperatingSystem.IsAndroid() && !OperatingSystem.IsIOS();
#if !GX2
            if (dual && !Vulkan.DualOutput)
                throw new InvalidOperationException("Missing 3DS dual Vulkan mode.");

            dual = dual && Vulkan.DualOutput;
#endif
            if (dual)
            {
                secondary = VulkanWindow.Create(title, height, width, flags);
                ExercisePair(secondary, width, height);
            }

            Console.WriteLine($"PASS {typeof(Vulkan).FullName} presentation and resize");
        }
        finally { Vulkan.Close(); }
    }
    finally
    {
        if (secondary != null) SDL_DestroyWindow(secondary);
        SDL_DestroyWindow(window);
    }
}

static unsafe void ExercisePair(SDL_Window* secondary, int width, int height)
{
    if (secondary == null || !Vulkan.AttachWindow(secondary)) throw new InvalidOperationException(SDL_GetError());

    DrawPair(secondary, width, height);
    DrawPair(secondary, height, width);
    if (VideoOptions.TargetFps != VideoOptions.NATIVE) ExercisePacer(width, height, secondary);
    var original = LiveOptions.Current;
    int[] rates = [VideoOptions.NATIVE, VideoOptions.STANDARD, VideoOptions.HIGH, VideoOptions.NATIVE, original.Rate];
    Array.ForEach(rates, rate =>
    {
        LiveOptions.Current = original with { Rate = rate };
        Vulkan.Tick();
        DrawPair(secondary, width, height);
        DrawPair(secondary, width, height);
        Vulkan.Check();
    });
    Console.WriteLine($"PASS {typeof(Vulkan).FullName} independent Vulkan swapchains");
}

static unsafe void DrawPair(SDL_Window* secondary, int width, int height)
{
    if (!SDL_SetWindowSize(secondary, width, height) || !SDL_SyncWindow(secondary))
        throw new InvalidOperationException(SDL_GetError());

    Vulkan.SelectWindow(secondary: true);
    try { Draw(width, height); }
    finally { Vulkan.SelectWindow(secondary: false); }

    Draw(height, width);
}

static unsafe void ExercisePacer(int width, int height, SDL_Window* second)
{
    const int sourceFps = 30, samples = 31, pollMs = 1;
    var timer = System.Diagnostics.Stopwatch.StartNew();
    const int firstSample = 0, halves = 2, nextSample = 1;
    Array.ForEach(Enumerable.Range(firstSample, samples).ToArray(), i =>
    {
        var swapped = i >= samples / halves;
        Draw(width, height, swapped);
        if (second != null)
        {
            Vulkan.SelectWindow(secondary: true);
            try { Draw(height, width, !swapped); }
            finally { Vulkan.SelectWindow(secondary: false); }
        }

        var deadline = (double)(i + nextSample) / sourceFps;
        Enumerable.InfiniteSequence(firstSample, nextSample).First(_ =>
        {
            if (timer.Elapsed.TotalSeconds >= deadline) return true;

            Vulkan.Tick();
            Vulkan.Check();
            SDL_PumpEvents();
            Thread.Sleep(pollMs);
            return false;
        });
    });

    Console.WriteLine($"PASS {VideoOptions.TargetFps} FPS presentation loop");
}

static unsafe void Draw(int width, int height, bool lower = false)
{
    const uint framebuffer = 0, color = 0x1800;
    const int attachment = 0, upperScreen = 0, lowerScreen = 1;
    const float red = 0.25f, green = 0.5f, blue = 1, opaque = 1;
    float* pixel = stackalloc float[] { lower ? blue : red, green, lower ? red : blue, opaque };
    Vulkan.Resize(width, height);
    Gl.ClearNamedFramebufferfv(framebuffer, color, attachment, pixel);
    Vulkan.Present(lower ? lowerScreen : upperScreen);
}

#if GX2
namespace Boom.Wiiu.Gpu
{
    internal static unsafe partial class Vulkan
    {
        private static void _OpenPipelines() { }
        private static void _ClosePipelines() { }
    }
}
#endif
