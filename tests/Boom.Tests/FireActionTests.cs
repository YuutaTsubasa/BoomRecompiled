using Boom.Ctr;
using static Boom.Ctr.FireActions;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class FireActionTests
{
    private const uint SONIC = 0, AMY = 1, TAILS = 2, STICKS = 3, KNUCKLES = 4;
    private const uint STARTUP = 0, JUMP = 0x301CB0;
    private const int EMPTY = 0, FIRST_FIRE = 1, FIRST_ICE = 2, SWITCH = 3, AIR_DASH = 4, BOTH = 5;
    private const int HAMMER = 96, TEAM = 97, ALTERNATE = 98;

    internal static void Run()
    {
        _Elements();
        _Heroes();
    }

    private static void _Elements()
    {
        List<int> earned = [];
        var run = new FireActions(earned.Add);
        run.Update(AMY, STARTUP, true);
        run.Update(AMY, FIRE, false);
        run.Update(AMY, ICE, false);
        run.Update(AMY, FIRE, true);
        run.Update(AMY, FIRE, false);
        Equal(EMPTY, earned.Count);
        void Pair()
        {
            run.Update(AMY, FIRE, true);
            run.Update(AMY, ICE, false);
            run.Update(AMY, ICE, true);
            run.Update(AMY, FIRE, false);
        }

        Pair();
        Pair();
        run.Reset();
        earned.Clear();
        Pair();
        Pair();
        Pair();
        Pair();
        Equal(true, earned.SequenceEqual([FIRST_ICE, FIRST_FIRE, BOTH]));
        Pair();
        Pair();
        Equal(true, earned.SequenceEqual([FIRST_ICE, FIRST_FIRE, BOTH, ALTERNATE]));
    }

    private static void _Heroes()
    {
        List<int> earned = [];
        var run = new FireActions(earned.Add);
        run.Update(AMY, FIRE, false);
        run.Move(JUMP);
        run.Move(DASH);
        run.Move(CHANGE);
        run.Update(AMY, FIRE, false);
        Equal(EMPTY, earned.Count);
        run.Move(POUND);
        void Select(uint hero)
        {
            run.Move(CHANGE);
            run.Update(hero, ICE, false);
        }

        Select(SONIC);
        run.Move(DASH);
        run.Move(DASH);
        run.Move(DASH_UP);
        run.Move(DASH_DOWN);
        Select(TAILS);
        Select(STICKS);
        run.Update(KNUCKLES, ICE, false);
        run.Reset();
        run.Update(KNUCKLES, FIRE, false);
        Equal(true, earned.SequenceEqual([HAMMER, SWITCH, AIR_DASH]));
        earned.Clear();
        Select(SONIC);
        Select(AMY);
        Select(STICKS);
        Select(SONIC);
        Equal(SWITCH, earned.Single());
        Select(TAILS);
        Equal(true, earned.SequenceEqual([SWITCH, TEAM]));
    }
}
