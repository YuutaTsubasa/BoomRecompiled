using Boom.Formats.Wiiu;

namespace Boom.Wiiu;

internal sealed class LanDecisions
{
    internal const uint FLOAT = 0x02006330, INTEGER = 0x0200629C;
    internal const uint TO_FLOAT = 0x0416763C, PAD_START = 0x03280688, JUMP_START = 0x03280BEC, FLIGHT = 0x03280D1C;
    internal const uint STEERING = 0x03495BD4, DURATION = 0x03495BA4, WEIGHT = 0x03495BC8, TARGET = 0x03495D8C;
    internal const uint ANGLE = 0x0347E1B0, HEIGHT = 0x0347E220;
    private const long RANGE = (long)uint.MaxValue + 1;
    private const uint NONE = 0;
    private static readonly (uint Address, uint Size, string Name)[] REQUIRED =
    [
        (TO_FLOAT, 40, "_f_lltof"),
        (0x03280358, 388, "ApplyInitialBouncePadVelocity__15CBrbAICompanionFv"),
        (0x032807BC, 1116, "StartJumpPadAnim__15CBrbAICompanionFRC11JumpPadData"),
        (0x03280C18, 1784, "UpdateBouncePadMotion__15CBrbAICompanionFv"),
        (FLOAT, 88, "cry_frand__Fv"),
        (INTEGER, 72, "cry_rand32__Fv"),
        (0x03495B24, 1072, "Update__21BrbManagedEnemyStructFf"),
        (0x0347E168, 372, "SpawnRings__15BrbDamageSystemSFUi17Vec3_tpl__tm__2_fT2ibT2T5")
    ];

    private readonly Dictionary<(uint Caller, uint Entity), Random> _streams = [];
    private readonly Dictionary<uint, ulong> _launches = [];
    private readonly Lock _gate = new();

    internal static bool Supported(IReadOnlyList<RplSymbol> symbols) =>
        REQUIRED.All(entry => symbols.Any(s => s.Value == entry.Address && s.Size == entry.Size && s.Name == entry.Name));

    private Random _Stream(uint caller, uint entity)
    {
        var key = (caller, entity);
        if (_streams.TryGetValue(key, out var stream)) return stream;

        var created = new Random(unchecked((int)(caller + entity)));
        _streams.Add(key, created);
        return created;
    }

    internal double FlightTime(uint caller, uint actor, ulong ticks, double fallback)
    {
        const double ticksPerSecond = 100000, halfMillisecond = 50, maxFlightTicks = 8 * ticksPerSecond;
        if (actor == NONE || caller is not (PAD_START or JUMP_START or FLIGHT)) return fallback;

        lock (_gate)
        {
            if (caller != FLIGHT) _launches[actor] = ticks;
            if (!_launches.TryGetValue(actor, out var start)) return fallback;

            var elapsed = (double)ticks - start;
            var snapped = Math.Round(elapsed * LanClock.HZ / ticksPerSecond) * ticksPerSecond / LanClock.HZ;
            return elapsed is >= 0 and <= maxFlightTicks && Math.Abs(elapsed - snapped) <= halfMillisecond
                ? (float)snapped : (float)elapsed;
        }
    }

    internal uint Turn(uint enemy, uint fallback)
    {
        if (enemy == NONE) return fallback;

        lock (_gate) return (uint)_Stream(STEERING, enemy).NextInt64(RANGE);
    }

    internal double Fraction(uint caller, uint id, double fallback)
    {
        if (id == NONE || caller is not (ANGLE or HEIGHT or DURATION or WEIGHT or TARGET)) return fallback;

        lock (_gate) return _Stream(caller, id).NextSingle();
    }
}
