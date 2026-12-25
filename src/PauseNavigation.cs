namespace Boom;

internal enum PauseAction { Forward, Consume, Settings }

internal sealed class PauseNavigation
{
    private const int FIRST = 0, SECOND = 1;
    private bool _vertical, _block;
    private volatile bool _focused;
    internal bool Focused { get => _focused; private set => _focused = value; }

    internal PauseAction Route(int row, bool handheld, bool up, bool down, bool accept, bool back, bool click)
    {
        var held = up || down;
        var edge = held && !_vertical;
        _vertical = held;
        if (!held) _block = false;
        if (row < FIRST || back)
        {
            Focused = _block = false;
            return PauseAction.Forward;
        }

        if (click || Focused && accept) return PauseAction.Settings;

        if (edge) _Move(row, handheld, up, down);
        return Focused || _block ? PauseAction.Consume : PauseAction.Forward;
    }

    private void _Move(int row, bool handheld, bool up, bool down)
    {
        if (Focused && !handheld && down) return;

        if (Focused)
        {
            Focused = false;
            _block = !handheld || (up ? row == FIRST : row == SECOND);
        }
        else if (down && (!handheld || row == FIRST) || up && handheld && row == SECOND)
            Focused = true;
    }

    internal void ClearFocus() => Focused = false;
}
