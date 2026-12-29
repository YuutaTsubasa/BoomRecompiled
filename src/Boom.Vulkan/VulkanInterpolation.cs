using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Boom;

internal sealed unsafe class VulkanInterpolation
{
    private const string ENABLE = "boomEnableInterpolation";
    private const string SET_MODE = "boomSetInterpolation";
    private static delegate* unmanaged<void> _enable;
    private static delegate* unmanaged<uint, void> _setMode;
    private const string CAPTURE = "boomCaptureFrame", PRESENT = "boomInterpolate";
    private const string DID_PRESENT = "boomDidPresent";
    private static delegate* unmanaged<uint> _didPresent;
    private bool _game;
    private const string OLD_BACKEND = "[display] Frame interpolation requires updated Vulkan modules. Using native presentation.";
    private const int PRIMARY = 0, SECONDARY = 1;

    private static delegate* unmanaged<void> _capture;
    private static delegate* unmanaged<int, float, void> _present;
    private static readonly VulkanInterpolation MAIN = new(), OTHER = new();
    private static VulkanInterpolation _selected = MAIN;
    private readonly FramePacer _pacer = new(VideoOptions.TargetFps);
    private (int Width, int Height, int Source) _key;
    private (int Width, int Height) _size;

    internal static void Bind(nint module)
    {
        _capture = null;
        _present = null;
        _selected = MAIN;
        _didPresent = NativeLibrary.TryGetExport(module, DID_PRESENT, out var did) ? (delegate* unmanaged<uint>)did : null;
        MAIN._pacer.Reset();
        OTHER._pacer.Reset();
        _setMode = NativeLibrary.TryGetExport(module, SET_MODE, out var mode) ? (delegate* unmanaged<uint, void>)mode : null;

        if (!NativeLibrary.TryGetExport(module, ENABLE, out var enable) ||
            !NativeLibrary.TryGetExport(module, CAPTURE, out var capture) ||
            !NativeLibrary.TryGetExport(module, PRESENT, out var present))
        {
            if (VideoOptions.TargetFps != VideoOptions.NATIVE) Console.Error.WriteLine(OLD_BACKEND);
            return;
        }

        _enable = (delegate* unmanaged<void>)enable;
        _capture = (delegate* unmanaged<void>)capture;
        _present = (delegate* unmanaged<int, float, void>)present;
        _SetRate(VideoOptions.TargetFps);
    }

    internal static void Select(bool second) => _selected = second ? OTHER : MAIN;
    internal static void Resize(int width, int height)
    {
        var rate = VideoOptions.TargetFps;
        if (_capture != null && MAIN._pacer.Rate != rate) _SetRate(rate);
        _selected._size = (width, height);
    }

    private static void _SetRate(int rate)
    {
        const uint on = 1, off = 0;
        MAIN._pacer.SetRate(rate);
        OTHER._pacer.SetRate(rate);
        if (_setMode != null) _setMode(rate == VideoOptions.NATIVE ? off : on);
        else if (rate != VideoOptions.NATIVE) _enable();
    }

    internal static void Present(int source, bool game, delegate* unmanaged<void> native)
    {
        _selected._game = game;
        if (_capture == null || _selected._pacer.Rate == VideoOptions.NATIVE)
        {
            native();
            _selected._Count();
            return;
        }

        _capture();
        var next = (_selected._size.Width, _selected._size.Height, source);
        if (_selected._key != next)
        {
            _selected._key = next;
            _selected._pacer.Reset();
        }

        var now = Stopwatch.GetTimestamp();
        _selected._pacer.Push(now);
        _selected._Tick(now, _selected == MAIN ? PRIMARY : SECONDARY);
    }

    private void _Count()
    {
        if (!_game) return;

        FrameRate.Game.Presented(_didPresent == null || _didPresent() != 0);
    }

    internal static void Tick()
    {
        if (_present == null || MAIN._pacer.Rate == VideoOptions.NATIVE || MAIN._pacer.Rate != VideoOptions.TargetFps) return;

        var now = Stopwatch.GetTimestamp();
        MAIN._Tick(now, PRIMARY);
        OTHER._Tick(now, SECONDARY);
    }

    private void _Tick(long now, int output)
    {
        if (!_pacer.Due(now, out var fraction)) return;

        _present(output, fraction);
        _Count();
    }
}
