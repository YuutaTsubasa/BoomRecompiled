using Boom.Ctr;
using static Boom.Ctr.CrystalActions;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class CrystalActionTests
{
    private const int START = 0, SECOND = 1, SHORT = 2, ENOUGH = 4, LATER = 6;
    private const int FIRST_SLOT = 0, CLEARED_SLOT = 1, INVALID_SLOT = 3, JUST_SHORT = 11;
    private const int BREAK = 1, ROBOT = 2, SHIELD = 3, TEAM = 4, SUB = 5, BUTTON = 6, TUNNEL = 7;
    private const int RINGS = 46, KILLS = 47, SOLO = 48, FLIGHT = 50;
    private const uint SONIC = 0, TAILS = 1, KNUCKLES = 2, DEATH = 0x2C7C98;
    private const uint NONE = 0, BELOW = 499, TARGET = 500;

    internal static void Run()
    {
        _Abilities();
        _HomingImpact();
        _Attempt();
        _Beach();
        _Fortress();
    }

    private static void _HomingImpact()
    {
        const uint TRANSITION = 0x2CAFD4, JUMP = 0x2CB43C;
        List<int> earned = [];
        var run = new CrystalActions(earned.Add, _ => false);
        void Rebound()
        {
            run.Enter(SONIC, AIR);
            run.AirMove(SONIC, HOMING);
            run.BeginEnemyEvent();
            run.Enter(SONIC, AIR);
            run.AirMove(SONIC, TRANSITION);
            run.Enter(SONIC, AIR);
            run.AirMove(SONIC, JUMP);
        }

        run.Load(BEACH);
        Rebound();
        run.Destroy(false, false, true);
        run.Destroy(true, true, true);
        run.Destroy(true, false);
        run.BeginEnemyEvent();
        run.Destroy(true, false, true);
        Rebound();
        run.Load(FORTRESS);
        run.Destroy(true, false, true);
        Equal(START, earned.Count);
        Rebound();
        run.Destroy(true, false, true);
        run.Destroy(true, false, true);
        Equal(ROBOT, earned.Single());
    }

    private static void _Abilities()
    {
        List<int> earned = [];
        var run = new CrystalActions(earned.Add, _ => false);
        run.Shield();
        run.Load(BEACH);
        run.Enter(SONIC, AIR);
        run.Destroy(false, false);
        run.AirMove(SONIC, DASH);
        run.Destroy(true, false);
        Equal(START, earned.Count);
        run.Destroy(false, false);
        run.AirMove(SONIC, HOMING);
        run.Destroy(false, false);
        Equal(BREAK, earned.Single());
        run.Destroy(true, false);
        run.Shield();
        run.Enter(SONIC, SWITCH);
        run.Enter(TAILS, SWITCH);
        run.Enter(TAILS, AIR);
        Equal(false, earned.Contains(TEAM));
        run.AirMove(TAILS, HOVER);
        run.SeaFox();
        run.Button();
        run.Enter(KNUCKLES, DIG);
        run.Enter(KNUCKLES, DEATH);
        Equal(false, earned.Contains(TUNNEL));
        run.Enter(KNUCKLES, DIG);
        run.Enter(KNUCKLES, AIR);
        Equal(true, earned.SequenceEqual([BREAK, ROBOT, SHIELD, TEAM, SUB, BUTTON, TUNNEL]));
    }

    private static void _Attempt()
    {
        List<int> earned = [];
        var run = new CrystalActions(earned.Add, _ => false);
        run.Load(BEACH);
        run.Update(SECOND, BELOW, FIRST_SLOT);
        run.Update(SHORT, BELOW, FIRST_SLOT);
        run.Destroy(false, true);
        run.Destroy(true, false);
        void Attack() => Array.ForEach(Enumerable.Range(START, JUST_SHORT).ToArray(), _ => run.Destroy(true, true));
        Attack();
        run.Update(START, NONE, FIRST_SLOT);
        Attack();
        Equal(START, earned.Count);
        run.Destroy(true, true);
        run.Update(SECOND, TARGET, FIRST_SLOT);
        run.Update(SHORT, TARGET, FIRST_SLOT);
        Equal(true, earned.SequenceEqual([KILLS, RINGS]));
        earned.Clear();
        run.Load(FORTRESS);
        run.Update(SECOND, TARGET, FIRST_SLOT);
        Equal(RINGS, earned.Single());
    }

    private static void _Beach()
    {
        List<int> earned = [];
        var run = new CrystalActions(earned.Add, slot => slot == CLEARED_SLOT);
        void Start(int slot)
        {
            run.Load(BEACH);
            run.Update(SECOND, NONE, slot);
            run.Enter(SONIC, GROUND);
        }

        Start(FIRST_SLOT);
        run.Finish();
        Start(INVALID_SLOT);
        run.Finish();
        Start(CLEARED_SLOT);
        run.Enter(SONIC, SWITCH);
        run.Enter(TAILS, AIR);
        run.Enter(SONIC, GROUND);
        run.Finish();
        Start(CLEARED_SLOT);
        Equal(START, earned.Count);
        run.Finish();
        Equal(SOLO, earned.Single());
    }

    private static void _Fortress()
    {
        List<int> earned = [];
        var run = new CrystalActions(earned.Add, _ => false);
        void Fly(string stage)
        {
            run.Load(stage);
            run.Update(SECOND, NONE, FIRST_SLOT);
            run.Enter(TAILS, AIR);
            run.AirMove(TAILS, HOVER);
        }

        Fly(BEACH);
        run.Update(ENOUGH, NONE, FIRST_SLOT);
        run.Finish();
        Fly(FORTRESS);
        run.Update(SHORT, NONE, FIRST_SLOT);
        run.Enter(TAILS, GROUND);
        run.Update(LATER, NONE, FIRST_SLOT);
        run.Finish();
        Fly(FORTRESS);
        run.Update(ENOUGH, NONE, FIRST_SLOT);
        Equal(START, earned.Count);
        run.Finish();
        Equal(FLIGHT, earned.Single());
    }
}
