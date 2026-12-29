using System.Runtime.InteropServices;
using SDL;

namespace Boom.Wiiu;

internal sealed class EmbeddedPointer(Func<SDL_Point?> centerPoint, Func<SDL_Point?> position,
    Func<int, int, bool> move, Action<bool> show)
{
    [DllImport("user32", EntryPoint = "GetCursorPos")] private static extern bool _Position(out SDL_Point point);
    [DllImport("user32", EntryPoint = "SetCursorPos")] private static extern bool _Move(int x, int y);
    [DllImport("user32", EntryPoint = "ShowCursor")] private static extern int _Show(bool visible);
    private SDL_Point _anchor, _original;
    internal bool Active { get; private set; }

    internal static EmbeddedPointer Windows(Func<SDL_Point?> center) =>
        new(center, () => _Position(out var point) ? point : null, _Move, visible => _Show(visible));

    internal bool Capture()
    {
        if (centerPoint() is not { } center || position() is not { } original || !move(center.x, center.y))
            return false;

        _original = original;
        _anchor = center;
        show(false);
        Active = true;
        return true;
    }

    internal bool Poll(MouseInput mouse)
    {
        if (centerPoint() is not { } center || position() is not { } current) return false;

        if (current.x == center.x && current.y == center.y)
        {
            _anchor = center;
            return true;
        }

        if (!move(center.x, center.y)) return false;

        if (_anchor.x == center.x && _anchor.y == center.y) mouse.Motion(current.x - center.x, current.y - center.y);
        _anchor = center;
        return true;
    }

    internal void Release()
    {
        if (!Active) return;

        Active = false;
        show(true);
        if (centerPoint() == null) return;

        move(_original.x, _original.y);
    }
}
