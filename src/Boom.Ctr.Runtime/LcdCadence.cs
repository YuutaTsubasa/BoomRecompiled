using System.Diagnostics;

namespace Boom.Ctr;

internal sealed class LcdCadence
{
    internal readonly record struct View(int Source, int TargetFps, int Width, int Height, int ViewWidth, ScreenComposition.Layer[] Layers);
    private const int INTERPOLATED_REFRESH = 20, NATIVE_REFRESH = 10;
    private uint[]? _upper, _lower;
    private View? _view;
    private long _lastUpload;

    internal FrameRate Updates { get; } = new();

    private static bool _Changed(ReadOnlySpan<uint> pixels, ref uint[]? previous)
    {
        if (previous == null)
        {
            previous = pixels.ToArray();
            return true;
        }

        if (pixels.SequenceEqual(previous)) return false;

        pixels.CopyTo(previous);
        return true;
    }

    internal bool ShouldUpload(ReadOnlySpan<uint> top, ReadOnlySpan<uint> bottom, View? view, long now)
    {
        var changed = _Changed(top, ref _upper);
        Updates.Presented(changed);
        var previous = _view;
        _view = view;
        if (view is not { } current) return true;

        var lowerChanged = _Changed(bottom, ref _lower);
        var refresh = current.TargetFps == VideoOptions.NATIVE ? NATIVE_REFRESH : INTERPOLATED_REFRESH;
        if (!changed && !lowerChanged && previous == view && now - _lastUpload < Stopwatch.Frequency / refresh)
            return false;

        _lastUpload = now;
        return true;
    }
}
