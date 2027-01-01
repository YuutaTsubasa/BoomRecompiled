using static BitHelper;
using SDL;
using static SDL.SDL3;
using static Boom.Wiiu.VpadButtons;

namespace Boom.Wiiu;

internal static unsafe partial class Display
{
    public static uint ButtonByName(string name) => name.ToUpperInvariant() switch
    {
        nameof(A) => A, nameof(B) => B, nameof(X) => X, nameof(Y) => Y, nameof(LEFT) => LEFT, nameof(RIGHT) => RIGHT, nameof(UP) => UP, nameof(DOWN) => DOWN,
        nameof(ZL) => ZL, nameof(ZR) => ZR, nameof(L) => L, nameof(R) => R, nameof(PLUS) or PLUS_KEY => PLUS, nameof(MINUS) or MINUS_KEY => MINUS,
        nameof(STICK_L) => STICK_L, nameof(STICK_R) => STICK_R,
        STICK_UP => STICK_BIT_UP, STICK_DOWN => STICK_BIT_DOWN, STICK_LEFT => STICK_BIT_LEFT, STICK_RIGHT => STICK_BIT_RIGHT,
        _ => throw new ArgumentException($"unknown button {name}"),
    };

    private static uint _ReadButtons(ControlMap map, bool keyboard, List<nint> pads, out float lx, out float ly, out float rx, out float ry)
    {
        lx = ly = rx = ry = NO_INPUT;
        if (!keyboard) return _ReadPads(map, pads, NO_INPUT, pads.Count, NO_INPUT, ref lx, ref ly, ref rx, ref ry);

        int count;
        var keys = SDL_GetKeyboardState(&count);
        var b = _KeyboardButtons(map, keys, count);
        if (GameOverlay.Key(keys, count, ControlId.MoveUp, map)) ly = FULL_AXIS;
        if (GameOverlay.Key(keys, count, ControlId.MoveDown, map)) ly = -FULL_AXIS;
        if (GameOverlay.Key(keys, count, ControlId.MoveLeft, map)) lx = -FULL_AXIS;
        if (GameOverlay.Key(keys, count, ControlId.MoveRight, map)) lx = FULL_AXIS;

        return _ReadPads(map, pads, NO_INPUT, pads.Count, b, ref lx, ref ly, ref rx, ref ry);
    }

    private static uint _ReadPads(ControlMap map, List<nint> pads, int start, int end, uint b, ref float lx, ref float ly, ref float rx, ref float ry)
    {
        const int halves = 2;
        if (start >= end) return b;

        var index = start + (end - start) / halves;
        b = _ReadPads(map, pads, start, index, b, ref lx, ref ly, ref rx, ref ry);
        var pad = (SDL_Gamepad*)pads[index];
        b = _PadButtons(map, pad, b);
        if (GameOverlay.Button(pad, ControlId.MoveUp, map)) ly = FULL_AXIS;
        if (GameOverlay.Button(pad, ControlId.MoveDown, map)) ly = -FULL_AXIS;
        if (GameOverlay.Button(pad, ControlId.MoveLeft, map)) lx = -FULL_AXIS;
        if (GameOverlay.Button(pad, ControlId.MoveRight, map)) lx = FULL_AXIS;

        float Axis(SDL_GamepadAxis a)
        {
            var v = SDL_GetGamepadAxis(pad, a) / AXIS_MAX;
            return MathF.Abs(v) < DEADZONE ? NO_INPUT : Math.Clamp(v, -FULL_AXIS, FULL_AXIS);
        }

        lx = lx != 0 ? lx : Axis(SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTX);
        ly = ly != 0 ? ly : -Axis(SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTY);
        rx = Axis(SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTX);
        ry = -Axis(SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTY);
        return _ReadPads(map, pads, index + 1, end, b, ref lx, ref ly, ref rx, ref ry);
    }

    private static uint _PadButtons(ControlMap map, SDL_Gamepad* pad, uint b)
    {
        bool G(ControlId id) => GameOverlay.Button(pad, id, map);
        if (G(ControlId.A) || G(ControlId.AltA)) b = Combine(b, A);
        if (G(ControlId.B) || G(ControlId.AltB)) b = Combine(b, B);
        if (G(ControlId.X)) b = Combine(b, X);
        if (G(ControlId.Y)) b = Combine(b, Y);
        if (G(ControlId.L)) b = Combine(b, L);
        if (G(ControlId.R)) b = Combine(b, R);
        if (G(ControlId.Start) || G(ControlId.AltStart)) b = Combine(b, PLUS);
        if (G(ControlId.Select)) b = Combine(b, MINUS);
        if (G(ControlId.Up)) b = Combine(b, UP);
        if (G(ControlId.Down)) b = Combine(b, DOWN);
        if (G(ControlId.Left)) b = Combine(b, LEFT);
        if (G(ControlId.Right)) b = Combine(b, RIGHT);
        return _PadExtras(map, pad, b);
    }

    private static uint _PadExtras(ControlMap map, SDL_Gamepad* pad, uint b)
    {
        bool G(ControlId id) => GameOverlay.Button(pad, id, map);
        if (G(ControlId.ZL)) b = Combine(b, ZL);
        if (G(ControlId.ZR)) b = Combine(b, ZR);
        if (G(ControlId.LeftStick)) b = Combine(b, STICK_L);
        if (G(ControlId.RightStick)) b = Combine(b, STICK_R);
        return b;
    }

    private static uint _KeyboardButtons(ControlMap map, SDLBool* keys, int count)
    {
        uint b = NO_INPUT;
        bool K(ControlId id) => GameOverlay.Key(keys, count, id, map);
        if (K(ControlId.A) || K(ControlId.AltA)) b = Combine(b, A);
        if (K(ControlId.B) || K(ControlId.AltB)) b = Combine(b, B);
        if (K(ControlId.X)) b = Combine(b, X);
        if (K(ControlId.Y)) b = Combine(b, Y);
        if (K(ControlId.L)) b = Combine(b, L);
        if (K(ControlId.R)) b = Combine(b, R);
        if (K(ControlId.Start) || K(ControlId.AltStart)) b = Combine(b, PLUS);
        if (K(ControlId.Select)) b = Combine(b, MINUS);
        if (K(ControlId.Up)) b = Combine(b, UP);
        if (K(ControlId.Down)) b = Combine(b, DOWN);
        if (K(ControlId.Left)) b = Combine(b, LEFT);
        if (K(ControlId.Right)) b = Combine(b, RIGHT);
        return _KeyboardExtras(map, keys, count, b);
    }

    private static uint _KeyboardExtras(ControlMap map, SDLBool* keys, int count, uint b)
    {
        bool K(ControlId id) => GameOverlay.Key(keys, count, id, map);
        if (K(ControlId.ZL)) b = Combine(b, ZL);
        if (K(ControlId.ZR)) b = Combine(b, ZR);
        if (K(ControlId.LeftStick)) b = Combine(b, STICK_L);
        if (K(ControlId.RightStick)) b = Combine(b, STICK_R);
        return b;
    }
}
