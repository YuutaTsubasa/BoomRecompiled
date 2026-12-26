using System.Runtime.InteropServices;

namespace Boom.Wiiu;

// The launcher owns the foreground window, but its child does the rendering.
// Ask Windows to treat that work as time-sensitive only during active play.
internal sealed class EmbeddedPerformance : IDisposable
{
    private const uint VERSION = 1, EXECUTION_SPEED = 1, AUTOMATIC = 0;
    private const int POWER_THROTTLING = 4, WINDOWS = 10, BUILD = 22000;
    private static readonly nint PROCESS = new(-1);

    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct Policy(uint Version, uint ControlMask, uint StateMask);

    [DllImport("kernel32", EntryPoint = "GetProcessInformation")]
    private static extern bool _Get(nint process, int kind, ref Policy policy, int size);

    [DllImport("kernel32", EntryPoint = "SetProcessInformation")]
    private static extern bool _Set(nint process, int kind, in Policy policy, int size);

    private static readonly Policy AUTOMATIC_POLICY = new(VERSION, AUTOMATIC, AUTOMATIC);
    private static readonly Policy PLAYING = new(VERSION, EXECUTION_SPEED, AUTOMATIC);
    private readonly Func<Policy?> _read;
    private readonly Func<Policy, bool> _write;
    private bool _foreground, _requested;

    internal EmbeddedPerformance() : this(_Read, _Write) { }

    internal EmbeddedPerformance(Func<Policy?> read, Func<Policy, bool> write)
    {
        _read = read;
        _write = write;
    }

    private static Policy? _Read()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(WINDOWS, 0, BUILD)) return null;

        var policy = AUTOMATIC_POLICY;
        return _Get(PROCESS, POWER_THROTTLING, ref policy, Marshal.SizeOf<Policy>()) ? policy : null;
    }

    private static bool _Write(Policy policy) =>
        _Set(PROCESS, POWER_THROTTLING, in policy, Marshal.SizeOf<Policy>());

    internal void Update(bool foreground)
    {
        if (_foreground == foreground) return;

        _foreground = foreground;
        if (foreground)
        {
            // Preserve explicit efficiency mode and timer resolution settings.
            _requested = _read() is { ControlMask: AUTOMATIC } && _write(PLAYING);
            return;
        }

        if (_requested && _read() == PLAYING) _write(AUTOMATIC_POLICY);
        _requested = false;
    }

    public void Dispose() => Update(false);
}
