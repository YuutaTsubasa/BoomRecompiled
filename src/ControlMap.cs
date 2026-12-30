using SDL;
using static SDL.SDL_GamepadButton;
using static SDL.SDL_Scancode;
using static Boom.ControlId;

namespace Boom;

internal enum ControlId
{
    None, Up, Down, Left, Right, A, B, X, Y, L, R, ZL, ZR, Start, Select, LeftStick, RightStick,
    MoveUp, MoveDown, MoveLeft, MoveRight, Expand, Cycle, Swap, Confirm, Back, Settings, Previous,
    Next, Game, Controls, AltUp, AltDown, AltLeft, AltRight, AltA, AltB, AltConfirm, AltStart, AltBack
}

internal readonly record struct Binding(ControlId Id, string Name, SDL_Scancode Key = SDL_SCANCODE_UNKNOWN,
    SDL_GamepadButton Pad = SDL_GAMEPAD_BUTTON_INVALID);

internal sealed class ControlMap
{
    internal const string SETTING = "BOOM_CONTROLS", EXTENSION = ".controls";
    internal const SDL_GamepadButton LT = (SDL_GamepadButton)100, RT = (SDL_GamepadButton)101;
    internal const SDL_GamepadButton STICK_UP = (SDL_GamepadButton)102, STICK_DOWN = (SDL_GamepadButton)103;
    internal const SDL_GamepadButton STICK_LEFT = (SDL_GamepadButton)104, STICK_RIGHT = (SDL_GamepadButton)105;
    internal static bool IsStick(SDL_GamepadButton pad) => pad is STICK_UP or STICK_DOWN or STICK_LEFT or STICK_RIGHT;
    internal bool Handheld { get; }
    private readonly Dictionary<ControlId, SDL_GamepadButton> _alternateSticks = new();
    internal SDL_GamepadButton AlternateStick(ControlId id) => _alternateSticks.GetValueOrDefault(id, SDL_GAMEPAD_BUTTON_INVALID);
    private const string TEMP = ".tmp";
    private const char SEPARATOR = ' ';
    private const int FIELDS = 3, KEY_FIELD = 1, PAD_FIELD = 2;
    private readonly Binding[] _defaults;
    private readonly Dictionary<ControlId, Binding> _rows;
    internal ControlId[] Actions { get; }
    internal MouseProfile Mouse { get; private set; } = new();
    internal void ResetMouse() => Mouse = new();
    private bool _tv => _rows.ContainsKey(RightStick);
    internal Binding this[ControlId id] => _rows[id];
    internal SDL_Scancode Key(ControlId id) => _rows[id].Key;
    private readonly Func<bool>? _southConfirm;
    private bool _automatic = true;
    private const string AUTO = "Auto";
    internal SDL_GamepadButton DefaultConfirm => _southConfirm?.Invoke() == true ? SDL_GAMEPAD_BUTTON_SOUTH : SDL_GAMEPAD_BUTTON_EAST;
    internal SDL_GamepadButton DefaultBack => _southConfirm?.Invoke() == true ? SDL_GAMEPAD_BUTTON_EAST : SDL_GAMEPAD_BUTTON_SOUTH;
    internal SDL_GamepadButton Pad(ControlId id) => id switch
    {
        Confirm when _automatic => DefaultConfirm,
        Back when _automatic => DefaultBack,
        _ => _rows[id].Pad
    };
    internal string PadLabel(ControlId id) => PadName(Pad(id));

    private ControlMap(Binding[] defaults, Func<bool>? southConfirm = null)
    {
        _southConfirm = southConfirm;
        _defaults = defaults;
        Actions = defaults.Select(row => row.Id).ToArray();
        _rows = defaults.ToDictionary(row => row.Id);
        Handheld = !_tv && _rows.ContainsKey(MoveUp);
    }

    private const string LABEL_D_PAD_UP = "D-pad up", LABEL_D_PAD_DOWN = "D-pad down";
    private const string LABEL_D_PAD_LEFT = "D-pad left", LABEL_D_PAD_RIGHT = "D-pad right";
    private const string LABEL_NEXT_GAME = "Next game", LABEL_PREVIOUS_TAB = "Previous tab";
    private const string LABEL_NEXT_TAB = "Next tab", LABEL_SWAP_SCREENS = "Swap screens";
    private const string LABEL_UP_ALT = "Up (alt)", LABEL_DOWN_ALT = "Down (alt)";
    private const string LABEL_LEFT_ALT = "Left (alt)", LABEL_RIGHT_ALT = "Right (alt)";
    private const string LABEL_CONFIRM_ALT = "Confirm (alt)", LABEL_CONFIRM_EXTRA = "Confirm (extra)";
    private const string LABEL_BACK_ALT = "Back (alt)", LABEL_MOVE_UP = "Move up";
    private const string LABEL_MOVE_DOWN = "Move down", LABEL_MOVE_LEFT = "Move left";
    private const string LABEL_MOVE_RIGHT = "Move right", LABEL_PLUS = "Plus";
    private const string LABEL_MINUS = "Minus", LABEL_LEFT_STICK_CLICK = "Left stick click";
    private const string LABEL_TAP_TOUCH_SCREEN = "Tap touch screen", LABEL_ENLARGE_TOUCH = "Enlarge touch";
    private const string LABEL_CYCLE_LAYOUT = "Cycle layout", LABEL_PLUS_ALT = "Plus (alt)";
    private const string LABEL_START_ALT = "Start (alt)", LABEL_RIGHT_STICK_CLICK = "Right stick click";
    private const string LABEL_A_ALT = "A (alt)", LABEL_B_ALT = "B (alt)";
    private const string UNBOUND = "-", LABEL_EAST = "East";
    private const string LABEL_SOUTH = "South", LABEL_NORTH = "North";
    private const string LABEL_WEST = "West", LABEL_LB = "LB";
    private const string LABEL_RB = "RB", LABEL_L3 = "L3";
    private const string LABEL_STICK_UP = "LS up", LABEL_STICK_DOWN = "LS down";
    private const string LABEL_STICK_LEFT = "LS left", LABEL_STICK_RIGHT = "LS right";
    private const string LABEL_R3 = "R3", LABEL_D_UP = "D-up";
    private const string LABEL_D_DOWN = "D-down", LABEL_D_LEFT = "D-left";
    private const string LABEL_D_RIGHT = "D-right", LABEL_LT = "LT";
    private const string LABEL_RT = "RT", BUTTON_PREFIX = "SDL_GAMEPAD_BUTTON_";

    private static readonly Binding[] DIRECTIONS =
    [
        new(Up, LABEL_D_PAD_UP, SDL_SCANCODE_UP, SDL_GAMEPAD_BUTTON_DPAD_UP),
        new(Down, LABEL_D_PAD_DOWN, SDL_SCANCODE_DOWN, SDL_GAMEPAD_BUTTON_DPAD_DOWN),
        new(Left, LABEL_D_PAD_LEFT, SDL_SCANCODE_LEFT, SDL_GAMEPAD_BUTTON_DPAD_LEFT),
        new(Right, LABEL_D_PAD_RIGHT, SDL_SCANCODE_RIGHT, SDL_GAMEPAD_BUTTON_DPAD_RIGHT)
    ];

    internal static ControlMap Launcher(Func<bool>? southConfirm = null) => new([
        .. DIRECTIONS,
        new(Confirm, nameof(Confirm), SDL_SCANCODE_RETURN, SDL_GAMEPAD_BUTTON_EAST),
        new(Back, nameof(Back), SDL_SCANCODE_ESCAPE, SDL_GAMEPAD_BUTTON_SOUTH),
        new(Settings, nameof(Settings), SDL_SCANCODE_TAB, SDL_GAMEPAD_BUTTON_NORTH),
        new(Game, LABEL_NEXT_GAME, SDL_SCANCODE_C, SDL_GAMEPAD_BUTTON_WEST),
        new(Previous, LABEL_PREVIOUS_TAB, SDL_SCANCODE_Q, SDL_GAMEPAD_BUTTON_LEFT_SHOULDER),
        new(Next, LABEL_NEXT_TAB, SDL_SCANCODE_E, SDL_GAMEPAD_BUTTON_RIGHT_SHOULDER),
        new(Swap, LABEL_SWAP_SCREENS, SDL_SCANCODE_F4),
        new(Controls, nameof(Controls), Pad: SDL_GAMEPAD_BUTTON_RIGHT_STICK),
        new(AltUp, LABEL_UP_ALT, SDL_SCANCODE_W),
        new(AltDown, LABEL_DOWN_ALT, SDL_SCANCODE_S),
        new(AltLeft, LABEL_LEFT_ALT, SDL_SCANCODE_A),
        new(AltRight, LABEL_RIGHT_ALT, SDL_SCANCODE_D),
        new(AltConfirm, LABEL_CONFIRM_ALT, SDL_SCANCODE_SPACE, SDL_GAMEPAD_BUTTON_START),
        new(AltStart, LABEL_CONFIRM_EXTRA, SDL_SCANCODE_Z),
        new(AltBack, LABEL_BACK_ALT, Pad: SDL_GAMEPAD_BUTTON_BACK)
    ], southConfirm);

    private static Binding[] _Movement(bool tv) => [
        new(MoveUp, LABEL_MOVE_UP, tv ? SDL_SCANCODE_W : SDL_SCANCODE_UP, tv ? SDL_GAMEPAD_BUTTON_INVALID : STICK_UP),
        new(MoveDown, LABEL_MOVE_DOWN, tv ? SDL_SCANCODE_S : SDL_SCANCODE_DOWN, tv ? SDL_GAMEPAD_BUTTON_INVALID : STICK_DOWN),
        new(MoveLeft, LABEL_MOVE_LEFT, tv ? SDL_SCANCODE_A : SDL_SCANCODE_LEFT, tv ? SDL_GAMEPAD_BUTTON_INVALID : STICK_LEFT),
        new(MoveRight, LABEL_MOVE_RIGHT, tv ? SDL_SCANCODE_D : SDL_SCANCODE_RIGHT, tv ? SDL_GAMEPAD_BUTTON_INVALID : STICK_RIGHT),
    ];

    private static readonly Binding[] HANDHELD_DIRECTIONS =
    [
        new(Up, LABEL_D_PAD_UP, SDL_SCANCODE_I, SDL_GAMEPAD_BUTTON_DPAD_UP),
        new(Down, LABEL_D_PAD_DOWN, SDL_SCANCODE_K, SDL_GAMEPAD_BUTTON_DPAD_DOWN),
        new(Left, LABEL_D_PAD_LEFT, SDL_SCANCODE_J, SDL_GAMEPAD_BUTTON_DPAD_LEFT),
        new(Right, LABEL_D_PAD_RIGHT, SDL_SCANCODE_L, SDL_GAMEPAD_BUTTON_DPAD_RIGHT)
    ];

    internal static ControlMap Gameplay(bool tv) => new([
        .. _Movement(tv),
        new(A, nameof(A), tv ? SDL_SCANCODE_Z : SDL_SCANCODE_X, SDL_GAMEPAD_BUTTON_EAST),
        new(B, nameof(B), tv ? SDL_SCANCODE_X : SDL_SCANCODE_Z, SDL_GAMEPAD_BUTTON_SOUTH),
        new(X, nameof(X), tv ? SDL_SCANCODE_C : SDL_SCANCODE_S, SDL_GAMEPAD_BUTTON_NORTH),
        new(Y, nameof(Y), tv ? SDL_SCANCODE_V : SDL_SCANCODE_A, SDL_GAMEPAD_BUTTON_WEST),
        new(L, nameof(L), SDL_SCANCODE_Q, SDL_GAMEPAD_BUTTON_LEFT_SHOULDER),
        new(R, nameof(R), tv ? SDL_SCANCODE_E : SDL_SCANCODE_W, SDL_GAMEPAD_BUTTON_RIGHT_SHOULDER),
        new(ZL, nameof(ZL), tv ? SDL_SCANCODE_1 : SDL_SCANCODE_UNKNOWN, LT),
        new(ZR, nameof(ZR), tv ? SDL_SCANCODE_3 : SDL_SCANCODE_UNKNOWN, RT),
        new(Start, tv ? LABEL_PLUS : nameof(Start), SDL_SCANCODE_RETURN, SDL_GAMEPAD_BUTTON_START),
        new(Select, tv ? LABEL_MINUS : nameof(Select), tv ? SDL_SCANCODE_TAB : SDL_SCANCODE_BACKSPACE, SDL_GAMEPAD_BUTTON_BACK),
        new(LeftStick, tv ? LABEL_LEFT_STICK_CLICK : LABEL_TAP_TOUCH_SCREEN, Pad: SDL_GAMEPAD_BUTTON_LEFT_STICK),
        new(Expand, LABEL_ENLARGE_TOUCH, SDL_SCANCODE_F2, tv ? SDL_GAMEPAD_BUTTON_INVALID : SDL_GAMEPAD_BUTTON_RIGHT_STICK),
        new(Cycle, LABEL_CYCLE_LAYOUT, SDL_SCANCODE_F3),
        new(Swap, LABEL_SWAP_SCREENS, SDL_SCANCODE_F4),
        new(AltStart, tv ? LABEL_PLUS_ALT : LABEL_START_ALT, SDL_SCANCODE_ESCAPE),
        .. tv ? DIRECTIONS : HANDHELD_DIRECTIONS,
        .. tv ? new Binding[] {
            new(RightStick, LABEL_RIGHT_STICK_CLICK, Pad: SDL_GAMEPAD_BUTTON_RIGHT_STICK),
            new(AltA, LABEL_A_ALT, SDL_SCANCODE_SPACE),
            new(AltB, LABEL_B_ALT, SDL_SCANCODE_BACKSPACE) } : []
    ]);

    internal ControlId Keyboard(SDL_Scancode code) => code == SDL_SCANCODE_UNKNOWN ? None :
        Array.Find(Actions, id => Key(id) == code);

    internal ControlId Controller(SDL_GamepadButton button) => button == SDL_GAMEPAD_BUTTON_INVALID ? None :
        Array.Find(Actions, id => Pad(id) == button);

    internal static SDL_Scancode Navigation(ControlId id) => id switch
    {
        Up or AltUp => SDL_SCANCODE_UP,
        Down or AltDown => SDL_SCANCODE_DOWN,
        Left or AltLeft => SDL_SCANCODE_LEFT,
        Right or AltRight => SDL_SCANCODE_RIGHT,
        Confirm or AltConfirm or AltStart => SDL_SCANCODE_RETURN,
        Back or AltBack => SDL_SCANCODE_ESCAPE,
        Settings => SDL_SCANCODE_TAB,
        Previous => SDL_SCANCODE_Q,
        Next => SDL_SCANCODE_E,
        Game => SDL_SCANCODE_C,
        Swap => SDL_SCANCODE_F4,
        Controls => SDL_SCANCODE_F6,
        _ => SDL_SCANCODE_UNKNOWN
    };

    internal void Assign(ControlId action, SDL_Scancode code)
    {
        var other = Keyboard(code);
        if (other != None) _rows[other] = this[other] with { Key = Key(action) };
        _rows[action] = this[action] with { Key = code };
    }

    internal void Assign(ControlId action, SDL_GamepadButton pad)
    {
        var other = Controller(pad);
        if (_automatic && (action is Confirm or Back || other is Confirm or Back))
        {
            _rows[Confirm] = this[Confirm] with { Pad = DefaultConfirm };
            _rows[Back] = this[Back] with { Pad = DefaultBack };
            _automatic = false;
        }

        if (other != None) _rows[other] = this[other] with { Pad = Pad(action) };
        _rows[action] = this[action] with { Pad = pad };
        _RefreshAlternates();
    }

    internal void Reset()
    {
        _alternateSticks.Clear();
        ResetMouse();
        _automatic = true;
        Array.ForEach(_defaults, row => _rows[row.Id] = row);
    }

    internal void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string Button(ControlId id) => _automatic && id is Confirm or Back ? AUTO : ((int)Pad(id)).ToString();
        var lines = Actions.Select(id => string.Join(SEPARATOR, id, (int)Key(id), Button(id)));
        File.WriteAllLines(path + TEMP, _tv ? lines.Append(Mouse.Serialize()) : lines);
        File.Move(path + TEMP, path, true);
    }

    internal static bool Allowed(SDL_Scancode code) => code is > SDL_SCANCODE_UNKNOWN and < SDL_SCANCODE_COUNT
        and not (SDL_SCANCODE_F1 or SDL_SCANCODE_F6 or SDL_SCANCODE_F11 or SDL_SCANCODE_AC_BACK);

    private bool _Parse(string line)
    {
        if (_tv && line.StartsWith(MouseProfile.PREFIX, StringComparison.Ordinal))
        {
            Mouse = MouseProfile.Parse(line);
            return true;
        }

        return _ParseBinding(line.Split(SEPARATOR));
    }

    private bool _ParseBinding(string[] parts)
    {
        if (parts.Length != FIELDS || !Enum.TryParse<ControlId>(parts[0], out var id) || !_rows.ContainsKey(id)
            || !int.TryParse(parts[KEY_FIELD], out var key)) return false;

        var code = (SDL_Scancode)key;
        if (code != SDL_SCANCODE_UNKNOWN && !Allowed(code)) return false;

        if (id is Confirm or Back && parts[PAD_FIELD] == AUTO)
        {
            _rows[id] = this[id] with { Key = code };
            return true;
        }

        if (!int.TryParse(parts[PAD_FIELD], out var button)) return false;

        if (id is Confirm or Back) _automatic = false;
        var pad = (SDL_GamepadButton)button;

        if (!(Handheld && IsStick(pad)) && pad is not (LT or RT) && (pad < SDL_GAMEPAD_BUTTON_INVALID || pad >= SDL_GAMEPAD_BUTTON_COUNT)) return false;

        _rows[id] = this[id] with { Key = code, Pad = pad };
        return true;
    }

    private void _RefreshAlternates()
    {
        if (!Handheld) return;

        _alternateSticks.Clear();
        Array.ForEach(_defaults, row =>
        {
            if (!IsStick(row.Pad) || Controller(row.Pad) != None) return;

            var assigned = Pad(row.Id);
            if (assigned != SDL_GAMEPAD_BUTTON_INVALID && !IsStick(assigned)) _alternateSticks[row.Id] = row.Pad;
        });
    }

    private void _RestoreStick(ControlId move, ControlId direction, SDL_GamepadButton pad, SDL_GamepadButton stick)
    {
        if (Pad(move) == SDL_GAMEPAD_BUTTON_INVALID) Assign(move, stick);
        else if (Pad(move) == pad && Pad(direction) == SDL_GAMEPAD_BUTTON_INVALID) Assign(direction, stick);
    }

    private void _UpgradeHandheld()
    {
        if (!Handheld || Actions.Any(id => IsStick(Pad(id)))) return;

        _RestoreStick(MoveUp, Up, SDL_GAMEPAD_BUTTON_DPAD_UP, STICK_UP);
        _RestoreStick(MoveDown, Down, SDL_GAMEPAD_BUTTON_DPAD_DOWN, STICK_DOWN);
        _RestoreStick(MoveLeft, Left, SDL_GAMEPAD_BUTTON_DPAD_LEFT, STICK_LEFT);
        _RestoreStick(MoveRight, Right, SDL_GAMEPAD_BUTTON_DPAD_RIGHT, STICK_RIGHT);
    }

    internal void Load(string? path)
    {
        Reset();
        if (!File.Exists(path)) return;

        try
        {
            if (File.ReadAllLines(path).All(_Parse) &&
                Actions.All(id => Keyboard(Key(id)) is None || Keyboard(Key(id)) == id) &&
                Actions.All(id => Controller(Pad(id)) is None || Controller(Pad(id)) == id))
            {
                _UpgradeHandheld();
                _RefreshAlternates();
                if (Keyboard(SDL_SCANCODE_F7) != None) Mouse.Enabled = false;
                return;
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }

        Reset();
    }

    internal static string PadName(SDL_GamepadButton pad) => pad switch
    {
        SDL_GAMEPAD_BUTTON_INVALID => UNBOUND,
        SDL_GAMEPAD_BUTTON_EAST => LABEL_EAST,
        SDL_GAMEPAD_BUTTON_SOUTH => LABEL_SOUTH,
        SDL_GAMEPAD_BUTTON_NORTH => LABEL_NORTH,
        SDL_GAMEPAD_BUTTON_WEST => LABEL_WEST,
        SDL_GAMEPAD_BUTTON_LEFT_SHOULDER => LABEL_LB,
        SDL_GAMEPAD_BUTTON_RIGHT_SHOULDER => LABEL_RB,
        SDL_GAMEPAD_BUTTON_LEFT_STICK => LABEL_L3,
        SDL_GAMEPAD_BUTTON_RIGHT_STICK => LABEL_R3,
        SDL_GAMEPAD_BUTTON_DPAD_UP => LABEL_D_UP,
        SDL_GAMEPAD_BUTTON_DPAD_DOWN => LABEL_D_DOWN,
        SDL_GAMEPAD_BUTTON_DPAD_LEFT => LABEL_D_LEFT,
        SDL_GAMEPAD_BUTTON_DPAD_RIGHT => LABEL_D_RIGHT,
        SDL_GAMEPAD_BUTTON_START => nameof(Start),
        SDL_GAMEPAD_BUTTON_BACK => nameof(Back),
        STICK_UP => LABEL_STICK_UP,
        STICK_DOWN => LABEL_STICK_DOWN,
        STICK_LEFT => LABEL_STICK_LEFT,
        STICK_RIGHT => LABEL_STICK_RIGHT,
        LT => LABEL_LT,
        RT => LABEL_RT,
        _ => pad.ToString().Replace(BUTTON_PREFIX, string.Empty)
    };
}

internal sealed class ControlEvents
{
    internal const int TRIGGER = 16000;
    private const int RELEASE = 8000;
    private readonly HashSet<(SDL_JoystickID, SDL_GamepadButton)> _held = new();

    internal void Reset() => _held.Clear();

    private SDL_GamepadButton _Edge(SDL_JoystickID device, SDL_GamepadButton button, int value)
    {
        var key = (device, button);
        if (value < RELEASE) _held.Remove(key);
        return value > TRIGGER && _held.Add(key) ? button : SDL_GAMEPAD_BUTTON_INVALID;
    }

    private SDL_GamepadButton _Direction(SDL_Event e, SDL_GamepadButton negative, SDL_GamepadButton positive)
    {
        var first = _Edge(e.gaxis.which, negative, -e.gaxis.value);
        var second = _Edge(e.gaxis.which, positive, e.gaxis.value);
        return first != SDL_GAMEPAD_BUTTON_INVALID ? first : second;
    }

    internal SDL_GamepadButton Press(SDL_Event e, bool stick = false)
    {
        var type = (SDL_EventType)e.type;
        if (type == SDL_EventType.SDL_EVENT_GAMEPAD_REMOVED)
            _held.RemoveWhere(entry => entry.Item1 == e.gdevice.which);

        if (type == SDL_EventType.SDL_EVENT_GAMEPAD_BUTTON_DOWN) return (SDL_GamepadButton)e.gbutton.button;

        if (type != SDL_EventType.SDL_EVENT_GAMEPAD_AXIS_MOTION) return SDL_GAMEPAD_BUTTON_INVALID;

        return (SDL_GamepadAxis)e.gaxis.axis switch
        {
            SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFT_TRIGGER => _Edge(e.gaxis.which, ControlMap.LT, e.gaxis.value),
            SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHT_TRIGGER => _Edge(e.gaxis.which, ControlMap.RT, e.gaxis.value),
            SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTX when stick => _Direction(e, ControlMap.STICK_LEFT, ControlMap.STICK_RIGHT),
            SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTY when stick => _Direction(e, ControlMap.STICK_UP, ControlMap.STICK_DOWN),
            _ => SDL_GAMEPAD_BUTTON_INVALID
        };
    }
}
