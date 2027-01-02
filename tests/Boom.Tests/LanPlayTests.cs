using Boom.Wiiu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static partial class LanProbeTests
{
    private static void _Versions(Stream host, Stream guest)
    {
        const string current = "same game", other = "different build";
        static void Verify(Stream connection, string sample) =>
            LanSession.CheckVersion(connection, System.Text.Encoding.UTF8.GetBytes(sample));

        var matching = Task.Run(() => Verify(guest, current));
        Verify(host, current);
        matching.GetAwaiter().GetResult();
        var mismatch = Task.Run(() => Verify(guest, other));
        Throws<InvalidDataException>(() => Verify(host, current));
        Throws<InvalidDataException>(() => mismatch.GetAwaiter().GetResult());
    }

    private static void _Play(Stream host, Stream guest)
    {
        const float fraction = 0.317f;
        var input = P1 with { Lx = fraction };
        var peer = Task.Run(() => LanFrame.ExchangeLive(guest, false, FRAME, P2));
        var pair = LanFrame.ExchangeLive(host, true, FRAME, input);
        Equal(pair, peer.GetAwaiter().GetResult());
        Equal(P2, pair.Guest);
        Equal(input.Buttons, pair.Host.Buttons);
        Equal(false, input.Lx == pair.Host.Lx);

        var wrong = Task.Run(() => LanFrame.ExchangeLive(guest, false, FRAME, P2));
        Throws<InvalidDataException>(() => LanFrame.ExchangeLive(host, true, FRAME + 1, P1));
        Throws<InvalidDataException>(() => wrong.GetAwaiter().GetResult());
    }

    internal static void BounceTime()
    {
        const uint first = 1, second = 2, unknown = 0;
        const ulong early = 4000017, late = 4182553, step = 3333, fraction = 2000;
        const double fallback = 42, launch = 0;
        var host = new LanDecisions();
        var guest = new LanDecisions();
        static double Observe(LanDecisions clock, uint actor, ulong time) =>
            clock.FlightTime(LanDecisions.FLIGHT, actor, time, fallback);

        Equal(fallback, Observe(host, first, early));
        Equal(fallback, host.FlightTime(unknown, first, early, fallback));
        Equal(launch, host.FlightTime(LanDecisions.PAD_START, first, early, fallback));
        Equal(launch, guest.FlightTime(LanDecisions.PAD_START, first, late, fallback));
        Equal(launch, host.FlightTime(LanDecisions.JUMP_START, second, late, fallback));
        Equal(Observe(host, first, early + step), Observe(guest, first, late + step + 1));
        Equal((double)fraction, Observe(host, second, late + fraction));
        Equal(launch, host.FlightTime(LanDecisions.JUMP_START, first, late, fallback));
        Equal(launch, Observe(host, first, late));
    }

    internal static void EnemyChoices()
    {
        const uint first = 1, second = 2, unknown = 0, fallback = 42;
        const int samples = 64;
        const double previous = 0.75, limit = 1;
        var host = new LanDecisions();
        var guest = new LanDecisions();
        Equal(fallback, host.Turn(unknown, fallback));
        Equal(previous, host.Fraction(unknown, first, previous));
        Equal(previous, host.Fraction(LanDecisions.HEIGHT, unknown, previous));
        var choices = Enumerable.Range(0, samples).Select(_ => host.Turn(first, fallback)).ToList();
        Equal(true, choices.Any(value => value > int.MaxValue));
        Equal(true, choices.Any(value => value <= int.MaxValue));
        choices.ForEach(expected =>
        {
            guest.Turn(second, fallback);
            guest.Fraction(LanDecisions.DURATION, first, previous);
            Equal(expected, guest.Turn(first, unknown));
            var angle = guest.Fraction(LanDecisions.ANGLE, first, previous);
            host.Fraction(LanDecisions.HEIGHT, first, previous);
            Equal(angle, host.Fraction(LanDecisions.ANGLE, first, previous));
            Equal(true, angle is >= 0 and < limit);
        });
    }

    internal static void TemporarySave()
    {
        const string slot = "game_01.sav", parent = "../save/game_01.sav", rooted = "/save/game_01.sav";
        const string drive = "C:/save/game_01.sav", content = "test progress";
        string root;
        using (var first = new LanSave())
        using (var second = new LanSave())
        {
            root = first.Root;
            Equal(true, Directory.Exists(root));
            Equal(false, root == second.Root);
            Equal(null, first.Resolve(parent));
            Equal(null, first.Resolve(rooted));
            Equal(null, first.Resolve(drive));
            var file = first.Resolve(slot)!;
            Equal(Path.Combine(root, slot), file);
            File.WriteAllText(file, content);
            Equal(false, File.Exists(second.Resolve(slot)));
        }

        Equal(false, Directory.Exists(root));
    }
}
