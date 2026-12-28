using Boom.Formats.Wiiu;

namespace Boom.Wiiu;

internal sealed class LairVisibility
{
    private const string CAMERA = "GetCurrentCamera__9C3DEngineFv", VARIABLES = "GetCVars__9C3DEngineSFv";
    private const uint CAMERA_GETTER = 0x024B9B80, VARIABLES_GETTER = 0x024B9FD0;
    private const uint VIEW = 0x10BF48EC, CVARS = 0x10653764;
    private const uint X = 12, Y = 28, Z = 44, FORWARD_Z = 36, PORTALS = 328, WORD = 4;
    private const int GETTER_SIZE = 12;
    private const uint NONE = 0, ENABLED = 1, DISABLED = 0;
    private const float LEFT = 1038, RIGHT = 1043, NEAR = 918, FAR = 925, LOW = 100.5f, HIGH = 101.5f;
    private const float DOWNWARD = -0.58f, CONSOLE_HEIGHT = 99, JUMP_HEIGHT = 104;
    private readonly bool _supported;
    private volatile bool _active;
    private bool _inside;
    private uint _restore;

    internal LairVisibility(IReadOnlyList<RplSymbol> symbols)
    {
        _supported = symbols.Any(s => s.Name == CAMERA && s.Value == CAMERA_GETTER && s.Size == GETTER_SIZE) &&
            symbols.Any(s => s.Name == VARIABLES && s.Value == VARIABLES_GETTER && s.Size == GETTER_SIZE);
    }

    internal void SetLevel(bool lair) => _active = lair && _supported;

    private bool _AtBoard()
    {
        if (!M.IsMapped(VIEW, Z + WORD) || M.RF32(VIEW + X) is not (>= LEFT and <= RIGHT) ||
            M.RF32(VIEW + Y) is not (>= NEAR and <= FAR)) return false;

        var height = M.RF32(VIEW + Z);
        if (_inside) return height is >= CONSOLE_HEIGHT and <= JUMP_HEIGHT;

        return height is >= LOW and <= HIGH && M.RF32(VIEW + FORWARD_Z) <= DOWNWARD;
    }

    private static uint _PortalSetting()
    {
        if (!M.IsMapped(CVARS, WORD)) return NONE;

        var vars = M.R32(CVARS);
        return vars >= Runtime.DEFAULT_HEAP_START && vars <= Runtime.DEFAULT_HEAP_END - PORTALS - WORD &&
            vars % WORD == NONE && M.IsMapped(vars + PORTALS, WORD) ? vars + PORTALS : NONE;
    }

    internal void OnInput()
    {
        if (_restore != NONE)
        {
            if (_PortalSetting() == _restore && M.R32(_restore) == DISABLED) M.W32(_restore, ENABLED);
            _restore = NONE;
        }

        var inside = _active && _AtBoard();
        var entering = inside && !_inside;
        _inside = inside;
        if (!entering) return;

        _RefreshBoardVisibility();
    }

    private void _RefreshBoardVisibility()
    {
        var setting = _PortalSetting();
        if (setting == NONE || M.R32(setting) != ENABLED) return;

        _restore = setting;
        M.W32(setting, DISABLED);
    }
}
