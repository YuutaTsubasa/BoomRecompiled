namespace Boom.Wiiu;

public static unsafe partial class Guest
{
    private const int MISSING_FUNCTION = -1;
    private static delegate*<Cpu, void> _floatRoll, _integerRoll;

    internal static bool UseLanDecisions()
    {
        var fraction = _functions.Find(LanDecisions.FLOAT);
        var integer = _functions.Find(LanDecisions.INTEGER);
        if (fraction == MISSING_FUNCTION || integer == MISSING_FUNCTION) return false;

        _entries = (delegate*<Cpu, void>[])_entries.Clone();
        _floatRoll = _entries[fraction];
        _integerRoll = _entries[integer];
        _entries[fraction] = &_Fraction;
        _entries[integer] = &_Turn;
        return true;
    }

    private static uint _EnemyId(uint actor)
    {
        const uint entity = 8, id = 8, word = sizeof(uint), unknown = 0;
        static bool Valid(uint address, uint length) =>
            address >= Runtime.DEFAULT_HEAP_START && address < Runtime.DEFAULT_HEAP_END &&
            length <= Runtime.DEFAULT_HEAP_END - address && M.IsMapped(address, length);

        if (!Valid(actor, entity + word)) return unknown;

        var instance = M.R32(actor + entity);
        return Valid(instance, id + word) ? M.R32(instance + id) : unknown;
    }

    private static void _Turn(Cpu cpu)
    {
        var caller = cpu.lr;
        _integerRoll(cpu);
        if (caller != LanDecisions.STEERING || LanProbe.Pickups?.Decisions is not { } choices) return;

        cpu.r3 = choices.Turn(_EnemyId(cpu.r26), cpu.r3);
    }

    private static void _Fraction(Cpu cpu)
    {
        var caller = cpu.lr;
        _floatRoll(cpu);
        if (LanProbe.Pickups?.Decisions is not { } choices) return;

        const uint unknown = 0;
        var id = caller switch
        {
            LanDecisions.ANGLE or LanDecisions.HEIGHT => cpu.r28,
            LanDecisions.DURATION or LanDecisions.WEIGHT or LanDecisions.TARGET => _EnemyId(cpu.r26),
            _ => unknown
        };
        cpu.f1 = choices.Fraction(caller, id, cpu.f1);
    }
}
