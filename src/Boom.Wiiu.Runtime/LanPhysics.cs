using System.Globalization;
using Boom.Formats.Wiiu;

namespace Boom.Wiiu;

internal sealed class LanPhysics(bool serial = false)
{
    internal const uint SIGNAL = 0x02C78B40, WAIT = 0x02C7B5E8;
    internal const uint SET_POSITION = 0x020FA814, PLACEMENT = 0x031F6408;
    private const int TIMEOUT_MS = 2000;
    private const string TIMEOUT = "LAN probe timed out waiting for the physics worker to become idle.";
    private const string REPORT = "[placement-v1] after={0} waited={1}";
    private static readonly (uint Address, uint Size, string Name)[] REQUIRED =
    [
        (0x02C77F68, 0x112C, "Update__7CSystemFiT1"),
        (0x02C7B590, 0x27C, "Run__18CPhysicsThreadTaskFv"),
        (0x031F6154, 0x2E0, "SetActiveCharacters__15CBrbAICompanionSFUcP17Vec3_tpl__tm__2_f"),
        (SET_POSITION, 0x50, "SetPos__7CEntityFRC17Vec3_tpl__tm__2_fib")
    ];

    private readonly object _gate = new();
    private uint? _pending;

    internal static bool Supported(IReadOnlyList<RplSymbol> symbols) =>
        REQUIRED.All(entry => symbols.Any(s => s.Value == entry.Address && s.Size == entry.Size && s.Name == entry.Name));

    internal void Signal(uint address)
    {
        lock (_gate) _pending = address;
    }

    internal void Idle(uint address)
    {
        lock (_gate)
        {
            if (_pending != address) return;

            _pending = null;
            Monitor.PulseAll(_gate);
        }
    }

    internal void Finish(int timeoutMs = TIMEOUT_MS)
    {
        if (!serial) return;

        Join(timeoutMs);
    }

    internal void Place(int after, Action<string>? log)
    {
        var waited = Join(TIMEOUT_MS);
        log?.Invoke(string.Format(CultureInfo.InvariantCulture, REPORT, after, waited));
    }

    internal bool Join(int timeoutMs)
    {
        lock (_gate)
        {
            if (_pending == null) return false;

            if (!Monitor.Wait(_gate, timeoutMs) || _pending != null) throw new InvalidDataException(TIMEOUT);

            return true;
        }
    }
}
