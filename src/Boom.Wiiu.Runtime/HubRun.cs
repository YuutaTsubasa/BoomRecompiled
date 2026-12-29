using Boom.Formats.Wiiu;

namespace Boom.Wiiu;

internal sealed class HubRun
{
    internal const uint DISABLED = 0;
    private const string MOVE = "UpdateMovement__15CBrbAICompanionFv";
    private const string APPLY = "AddMovement__18CAnimatedCharacterFRC21SCharacterMoveRequest";
    private const string UPDATE = "StateUpdate__15CBrbAICompanionFf";
    private const int MOVE_SIZE = 4812, APPLY_SIZE = 236, UPDATE_SIZE = 6028;
    private const uint NONE = 0, STATE = 0x1B48, RUN = 2, SPRINT = 3, BASE_SPEED = 0x161C;
    private const uint MOVE_RETURN = 0xEA4, REQUEST = 0x108, X = 4, Y = 8, REQUEST_SIZE = 16;
    private const double UNCHANGED = 1;
    private readonly uint _target;
    internal uint ReturnAddress { get; }

    private HubRun(uint move, uint target)
    {
        ReturnAddress = move + MOVE_RETURN;
        _target = target;
    }

    internal static HubRun? Create(IReadOnlyList<RplSymbol> symbols)
    {
        if (!symbols.Any(s => s.Name == UPDATE && s.Size == UPDATE_SIZE)) return null;

        var move = symbols.FirstOrDefault(s => s.Name == MOVE && s.Size == MOVE_SIZE).Value;
        var apply = symbols.FirstOrDefault(s => s.Name == APPLY && s.Size == APPLY_SIZE).Value;
        return move == DISABLED || apply == DISABLED ? null : new(move, apply);
    }

    internal void Adjust(Cpu cpu, uint target, StoryCoop? story)
    {
        var boost = story?.Speed ?? RunSpeed.Off;
        if (boost == RunSpeed.Off) return;

        var actor = cpu.r30;
        var request = cpu.r4;
        if (target != _target || cpu.lr != ReturnAddress ||
            request != cpu.r1 + REQUEST || !M.IsMapped(request, REQUEST_SIZE) ||
            !StoryCoop.HumanHero(actor) || M.R32(actor + STATE) is not (RUN or SPRINT)) return;

        var x = M.RF32(request + X);
        var y = M.RF32(request + Y);
        var speed = M.RF32(actor + BASE_SPEED);
        var length = Math.Sqrt(x * x + y * y);
        if (!double.IsFinite(length) || length <= NONE || !double.IsFinite(speed) || speed <= NONE) return;

        var scale = boost.Multiplier() * Math.Min(UNCHANGED, speed / length);
        if (scale <= UNCHANGED) return;

        M.WF32D(request + X, x * scale);
        M.WF32D(request + Y, y * scale);
    }
}
