namespace Boom;

internal enum MenuKey { None, Toggle, Up, Down, Left, Right, Accept, Back }
internal enum MenuRow { Layout, Enlarge, Volume, DeadZone, Leave }

internal sealed class StickPress
{
    private const ulong NO_TAP = 0, GRACE_MS = 100, TAP_MS = 40;
    private bool _left, _right, _consumed;
    private ulong _leftAt, _rightAt, _leftTap, _rightTap;

    internal bool Change(bool left, bool down, ulong now, bool inMenu, out bool expand)
    {
        expand = false;
        ref var held = ref (left ? ref _left : ref _right);
        ref var start = ref (left ? ref _leftAt : ref _rightAt);
        ref var tap = ref (left ? ref _leftTap : ref _rightTap);
        if (held == down) return false;

        held = down;
        if (down) start = now;
        if (_left && _right && !_consumed)
        {
            Consume();
            return true;
        }

        if (inMenu && !down) Consume();
        if (!inMenu && !down && !_consumed)
        {
            expand = !left;
            if (now - start < GRACE_MS) tap = now + TAP_MS;
        }

        if (!_left && !_right) _consumed = false;
        return false;
    }

    internal void Consume()
    {
        _consumed = _left || _right;
        _leftTap = _rightTap = NO_TAP;
    }

    internal bool Pressed(bool left, ulong now) => !_consumed && (left
        ? _left && now - _leftAt >= GRACE_MS || now < _leftTap
        : _right && now - _rightAt >= GRACE_MS || now < _rightTap);
}

internal sealed class GameMenu
{
    internal const int PERCENT = 100;
    private const int MINIMUM = 0, NEXT = 1, INCREMENT = 5, MAX_ZONE = 50, DEFAULT_ZONE = 15;
    private const int COUNT = (int)MenuRow.Leave + 1;
    internal bool Open { get; private set; }
    internal bool Confirm { get; private set; }
    internal bool Exit { get; private set; }
    internal MenuRow Row { get; private set; }
    internal ScreenMode Mode;
    internal bool Expanded;
    internal int Volume { get; private set; } = PERCENT;
    internal int Zone { get; private set; } = DEFAULT_ZONE;
    internal float DeadZone => (float)Zone / PERCENT;

    internal void ClickTv(int x, int y)
    {
        const int backLeft = 40, backRight = 160, backTop = 560, backBottom = 687;
        const int left = 300, right = 980, first = 179, step = 80, height = 72, center = 796;
        if (x is >= backLeft and < backRight && y is >= backTop and < backBottom) { Key(MenuKey.Back); return; }

        if (x is < left or >= right || y < first || y >= first + step * COUNT || (y - first) % step >= height) return;

        Click((MenuRow)((y - first) / step), x < center);
    }

    internal void Click(MenuRow target, bool decrease)
    {
        if (!Open) return;

        if (Confirm && target != MenuRow.Leave) { Key(MenuKey.Back); return; }

        Row = target;
        var direction = decrease ? MenuKey.Left : MenuKey.Right;
        Key(target == MenuRow.Leave ? MenuKey.Accept : direction);
    }

    internal void Key(MenuKey key)
    {
        if (key == MenuKey.Toggle)
        {
            Open = !Open;
            Row = MenuRow.Layout;
            Confirm = false;
            return;
        }

        if (!Open || key == MenuKey.None) return;

        if (Confirm)
        {
            Exit = key == MenuKey.Accept;
            Confirm = false;
            return;
        }

        if (key == MenuKey.Back) { Open = false; return; }

        var delta = key is MenuKey.Up or MenuKey.Left ? -NEXT : NEXT;
        if (key is MenuKey.Up or MenuKey.Down)
        {
            Row = (MenuRow)(((int)Row + delta + COUNT) % COUNT);
            return;
        }

        switch (Row)
        {
            case MenuRow.Layout: Mode = Mode.Next(delta); Expanded = false; break;
            case MenuRow.Enlarge: Expanded = !Expanded; break;
            case MenuRow.Volume: Volume = Math.Clamp(Volume + delta * INCREMENT, MINIMUM, PERCENT); break;
            case MenuRow.DeadZone: Zone = Math.Clamp(Zone + delta * INCREMENT, MINIMUM, MAX_ZONE); break;
            case MenuRow.Leave: Confirm = key == MenuKey.Accept; break;
        }
    }
}
