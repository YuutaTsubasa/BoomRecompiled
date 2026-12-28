using static Boom.ControlId;

namespace Boom;

internal sealed class MouseProfile
{
    internal const string PREFIX = "Mouse ";
    internal const int MIN = 1, MAX = 10, DEFAULT = 5, BUTTONS = 5;
    private const int ENABLED = 0, SPEED = 1, INVERT = 2, OFFSET = 3;
    private const char SEPARATOR = ' ';
    private static readonly ControlId[] CHOICES =
    [
        None, Y, X, A, B, L, R, ZL, ZR, LeftStick, RightStick, Start, Select, Up, Down, Left, Right
    ];

    private ControlId[] _buttons = [Y, None, None, None, None];
    internal bool Enabled { get; set; }
    internal bool InvertY { get; set; }
    internal int Sensitivity { get; private set; } = DEFAULT;
    internal ControlId Action(byte button) => button is >= MIN and <= BUTTONS ? _buttons[button - MIN] : None;

    internal void Adjust(int delta) => Sensitivity = Math.Clamp(Sensitivity + delta, MIN, MAX);

    internal void Cycle(int index, int delta)
    {
        var current = Array.IndexOf(CHOICES, _buttons[index]);
        _buttons[index] = CHOICES[(current + CHOICES.Length + delta) % CHOICES.Length];
    }

    internal string Serialize() => PREFIX + string.Join(SEPARATOR, Enabled, Sensitivity, InvertY) +
        SEPARATOR + string.Join(SEPARATOR, _buttons);

    internal static MouseProfile Parse(string line)
    {
        var fields = line[PREFIX.Length..].Split(SEPARATOR);
        if (fields.Length != OFFSET + BUTTONS || !bool.TryParse(fields[ENABLED], out var enabled) ||
            !int.TryParse(fields[SPEED], out var speed) || speed is < MIN or > MAX ||
            !bool.TryParse(fields[INVERT], out var invert)) return new();

        var buttons = fields.Skip(OFFSET).Select(value =>
            Enum.TryParse<ControlId>(value, out var id) && CHOICES.Contains(id) ? id : None).ToArray();
        return new() { Enabled = enabled, Sensitivity = speed, InvertY = invert, _buttons = buttons };
    }
}
