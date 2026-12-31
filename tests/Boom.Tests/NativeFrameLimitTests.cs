using Boom.Formats.Wiiu;
using Boom.Wiiu;
using System.Diagnostics;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class NativeFrameLimitTests
{
    private const uint LIMIT = 0x1000, CALLER = 0x1080, GETTER = 0x2000, OTHER = 0x2100;
    private const uint BASE_RATE = 30, HIGH_RATE = 60, MOVIE_RATE = 24;
    private const int NO_WAITS = 0, ONE_WAIT = 1, TWO_WAITS = 2;
    private static readonly RplSymbol LIMIT_SYMBOL = new("LimitFramerate__29__N_13_DriverD3D_cpp_d5d1638eFv", LIMIT, 408, 0, 0);
    private static readonly RplSymbol GETTER_SYMBOL = new("GetIVal__23CXConsoleVariableIntRefCFv", GETTER, 12, 0, 0);

    internal static void LimitScope()
    {
        Equal(null, NativeFrameLimit.Create([]));
        Equal(null, NativeFrameLimit.Create([LIMIT_SYMBOL]));
        Equal(null, NativeFrameLimit.Create([GETTER_SYMBOL]));
        Equal(null, NativeFrameLimit.Create([LIMIT_SYMBOL with { Size = GETTER_SYMBOL.Size }, GETTER_SYMBOL]));
        Equal(null, NativeFrameLimit.Create([LIMIT_SYMBOL, GETTER_SYMBOL with { Size = LIMIT_SYMBOL.Size }]));
        Equal(null, NativeFrameLimit.Create([LIMIT_SYMBOL with { Value = uint.MaxValue }, GETTER_SYMBOL]));
        var limiter = NativeFrameLimit.Create([LIMIT_SYMBOL, GETTER_SYMBOL])!;
        Equal(true, limiter.Matches(CALLER, GETTER));
        Equal(false, limiter.Matches(LIMIT, GETTER));
        Equal(false, limiter.Matches(CALLER, OTHER));
    }

    internal static void RateChanges()
    {
        var now = Stopwatch.Frequency;
        var start = now;
        var deadlines = new List<long>();
        var limiter = NativeFrameLimit.Create([LIMIT_SYMBOL, GETTER_SYMBOL], () => now, deadline =>
        {
            deadlines.Add(deadline);
            now = deadline;
        })!;
        Equal(BASE_RATE, limiter.Apply(BASE_RATE, false));
        Equal(BASE_RATE, limiter.Apply(BASE_RATE, true));
        Equal(NO_WAITS, deadlines.Count);
        Equal(HIGH_RATE, limiter.Apply(BASE_RATE, true));
        var period = (long)Math.Round((double)Stopwatch.Frequency / HIGH_RATE);
        Equal(start + period, deadlines.Single());

        now += Stopwatch.Frequency;
        var afterStall = now;
        Equal(HIGH_RATE, limiter.Apply(BASE_RATE, true));
        Equal(ONE_WAIT, deadlines.Count);
        Equal(HIGH_RATE, limiter.Apply(BASE_RATE, true));
        Equal(afterStall + period, deadlines.Last());

        Equal(MOVIE_RATE, limiter.Apply(MOVIE_RATE, true));
        Equal(BASE_RATE, limiter.Apply(BASE_RATE, true));
        Equal(BASE_RATE, limiter.Apply(BASE_RATE, false));
        Equal(BASE_RATE, limiter.Apply(BASE_RATE, true));
        Equal(TWO_WAITS, deadlines.Count);
    }
}
