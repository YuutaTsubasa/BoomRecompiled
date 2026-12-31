using Boom.Ctr;
using System.Diagnostics;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class LcdCadenceTests
{
    private const int SOURCE = 0, FIRST = 0, START = 0, IDLE = 0, ONE_CHANGE = 1, TWO_CHANGES = 2;
    private const uint DARK = 0, LIGHT = uint.MaxValue;
    private static readonly long SECOND = Stopwatch.Frequency;
    private static readonly LcdCadence.View VIEW = new(SOURCE, VideoOptions.NATIVE, ScreenLayout.CANVAS_WIDTH,
        ScreenLayout.CANVAS_HEIGHT, ScreenLayout.CANVAS_WIDTH, []);

    internal static void Refresh()
    {
        var cadence = new LcdCadence();
        uint[] pixels = [DARK];
        Equal(true, cadence.ShouldUpload(pixels, [DARK], VIEW, START));
        Equal(false, cadence.ShouldUpload(pixels, [DARK], VIEW, START));
        Equal(true, cadence.ShouldUpload(pixels, [LIGHT], VIEW, START));
        pixels[FIRST] = LIGHT;
        Equal(true, cadence.ShouldUpload(pixels, [LIGHT], VIEW, START));
        var resized = VIEW with { Width = VIEW.Height };
        Equal(true, cadence.ShouldUpload(pixels, [LIGHT], resized, START));
        Equal(true, cadence.ShouldUpload(pixels, [LIGHT], null, START));
        Equal(true, cadence.ShouldUpload(pixels, [LIGHT], resized, START));
        Equal(false, cadence.ShouldUpload(pixels, [LIGHT], resized, START));
        Equal(true, cadence.ShouldUpload(pixels, [LIGHT], resized, SECOND));
        var interpolated = resized with { TargetFps = VideoOptions.STANDARD };
        Equal(true, cadence.ShouldUpload(pixels, [LIGHT], interpolated, SECOND));
        Equal(false, cadence.ShouldUpload(pixels, [LIGHT], interpolated, SECOND));
        Equal(true, cadence.ShouldUpload(pixels, [LIGHT], resized, SECOND));
    }

    internal static void Caption()
    {
        var output = new FrameRate();
        var cadence = new LcdCadence();
        var lcd = cadence.Updates;
        Equal<int?>(null, output.SampleTitle(START, lcd, VideoOptions.NATIVE));
        cadence.ShouldUpload([DARK], [DARK], VIEW, START);
        cadence.ShouldUpload([DARK], [LIGHT], VIEW, START);
        cadence.ShouldUpload([LIGHT], [LIGHT], VIEW, START);
        output.Presented(true);
        Equal<int?>(TWO_CHANGES, output.SampleTitle(SECOND, lcd, VideoOptions.NATIVE));
        cadence.ShouldUpload([DARK], [LIGHT], VIEW with { TargetFps = VideoOptions.STANDARD }, SECOND);
        output.Presented(true);
        output.Presented(true);
        var resumed = SECOND + SECOND;
        Equal<int?>(TWO_CHANGES, output.SampleTitle(resumed, lcd, VideoOptions.STANDARD));
        Equal<int?>(IDLE, output.SampleTitle(resumed + SECOND, lcd, VideoOptions.NATIVE));
        output.Presented(true);
        Equal<int?>(ONE_CHANGE, output.SampleTitle(resumed + resumed, null, VideoOptions.NATIVE));
    }
}
