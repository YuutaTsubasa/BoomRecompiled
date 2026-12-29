using static BitHelper;
using SDL;
using static SDL.SDL3;

namespace Boom.Ctr;

public static unsafe partial class Display
{
    private struct PadInput(List<nint> pads) : IPixelVisitor
    {
        public uint Buttons;
        public float CircleX, CircleY, DeltaX, DeltaY, Pull;
        public bool Tap;

        public void Visit(int index)
        {
            var pad = (SDL_Gamepad*)pads[index];
            Buttons = _PadButtons(pad, Buttons);
            _Move(pad, ControlId.MoveUp, PRESSED, ref CircleY);
            _Move(pad, ControlId.MoveDown, -PRESSED, ref CircleY);
            _Move(pad, ControlId.MoveLeft, -PRESSED, ref CircleX);
            _Move(pad, ControlId.MoveRight, PRESSED, ref CircleX);
            if (!ScreenComposition.Expand)
            {
                if (ScreenComposition.SlingshotActive)
                    Pull = Math.Max(Pull, SDL_GetGamepadAxis(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTY) / AXIS_MAX);
                return;
            }

            DeltaX += SDL_GetGamepadAxis(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTX) / AXIS_MAX;
            DeltaY += SDL_GetGamepadAxis(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTY) / AXIS_MAX;
            Tap = GameOverlay.Button(pad, ControlId.LeftStick) || Tap;
        }
    }

    private static void _Move(SDL_Gamepad* pad, ControlId id, float sign, ref float axis)
    {
        var map = GameOverlay.Controls;
        var binding = map.Pad(id);
        if (!ControlMap.IsStick(binding))
        {
            if (GameOverlay.Button(pad, id)) { axis = sign; return; }

            binding = map.AlternateStick(id);
            if (binding == SDL_GamepadButton.SDL_GAMEPAD_BUTTON_INVALID) return;
        }

        float amount = GameOverlay.StickValue(pad, binding) / AXIS_MAX;
        if (amount <= DEAD_ZONE) return;

        axis = sign * amount;
    }

    private const float DEAD_ZONE = 0.15f, AXIS_MAX = 32767f;
    private const int START_X = 640, START_Y = 360;
    private const ulong MAX_STEP_MS = 32UL;
    private const float STYLUS_SPEED = .85f;
    private const int POINTER_OFF = 0;
    private const float POINTER_THRESHOLD = .045f;
    private const int MIN_X = 160, MAX_X = 1119, MIN_Y = 0, MAX_Y = 719, POINTER_SHIFT = 16;

    private static ulong _lastInput;
    private static float _stylusX = START_X, _stylusY = START_Y;

    private static uint _PadButtons(SDL_Gamepad* pad, uint b)
    {
        bool G(ControlId id) => GameOverlay.Button(pad, id);
        if (G(ControlId.A)) b = Combine(b, A);
        if (G(ControlId.B)) b = Combine(b, B);
        if (G(ControlId.X)) b = Combine(b, X);
        if (G(ControlId.Y)) b = Combine(b, Y);
        if (G(ControlId.L)) b = Combine(b, L);
        if (G(ControlId.R)) b = Combine(b, R);
        if (G(ControlId.Start) || G(ControlId.AltStart)) b = Combine(b, START);
        if (G(ControlId.Select)) b = Combine(b, SELECT);
        if (G(ControlId.Up)) b = Combine(b, UP);
        if (G(ControlId.Down)) b = Combine(b, DOWN);
        if (G(ControlId.Left)) b = Combine(b, LEFT);
        if (G(ControlId.Right)) b = Combine(b, RIGHT);
        if (G(ControlId.ZL)) b = Combine(b, ZL);
        if (G(ControlId.ZR)) b = Combine(b, ZR);
        return b;
    }

    private static uint _KeyboardButtons(SDLBool* keys, int count)
    {
        uint b = NO_INPUT;
        bool K(ControlId id) => GameOverlay.Key(keys, count, id);
        if (K(ControlId.A)) b = Combine(b, A);
        if (K(ControlId.B)) b = Combine(b, B);
        if (K(ControlId.X)) b = Combine(b, X);
        if (K(ControlId.Y)) b = Combine(b, Y);
        if (K(ControlId.L)) b = Combine(b, L);
        if (K(ControlId.R)) b = Combine(b, R);
        if (K(ControlId.Start) || K(ControlId.AltStart)) b = Combine(b, START);
        if (K(ControlId.Select)) b = Combine(b, SELECT);
        if (K(ControlId.Up)) b = Combine(b, UP);
        if (K(ControlId.Down)) b = Combine(b, DOWN);
        if (K(ControlId.Left)) b = Combine(b, LEFT);
        if (K(ControlId.Right)) b = Combine(b, RIGHT);
        if (K(ControlId.ZL)) b = Combine(b, ZL);
        if (K(ControlId.ZR)) b = Combine(b, ZR);
        return b;
    }

    private static void _ReadInput(List<nint> pads, bool mouseDown, bool foreground)
    {
        int count;
        var keys = SDL_GetKeyboardState(&count);
        var input = new PadInput(pads)
        {
            Buttons = _KeyboardButtons(keys, count),
            CircleX = (GameOverlay.Key(keys, count, ControlId.MoveRight) ? PRESSED : IDLE) -
                (GameOverlay.Key(keys, count, ControlId.MoveLeft) ? PRESSED : IDLE),
            CircleY = (GameOverlay.Key(keys, count, ControlId.MoveUp) ? PRESSED : IDLE) -
                (GameOverlay.Key(keys, count, ControlId.MoveDown) ? PRESSED : IDLE),
            Tap = ScreenComposition.Expand && GameOverlay.Key(keys, count, ControlId.LeftStick)
        };
        PixelTraversal.Apply(ref input, FIRST_ITEM, pads.Count);
        Hid.Keys = MenuStartup.FilterInitialButtons(input.Buttons, Combine(Combine(A, B), START));
        Hid.SetCircle(input.CircleX, input.CircleY);
        _Touch(input.DeltaX, input.DeltaY, input.Tap, mouseDown);
        bool focused = foreground || SDL_GetKeyboardFocus() != null;
        Hid.SlingAxis = focused && pads.Count > 0 && !mouseDown && ScreenComposition.SlingshotActive
            ? input.Pull : SlingshotDrag.DISABLED;
    }

    private static void _Touch(float dx, float dy, bool tap, bool mouseDown)
    {
        float mx, my;
        SDL_GetMouseState(&mx, &my);
        int ww, wh;
        var secondary = TouchWindow.HasMouse;
        if (!secondary && SDL_GetMouseFocus() != _window) mouseDown = false;
        var lower = mouseDown && secondary != (TouchWindow.Swapped && !ScreenComposition.Expand);
        SDL_GetWindowSize(secondary ? TouchWindow.Window : _window, &ww, &wh);
        var (lx, ly, sc) = ScreenComposition.Fit(ww, wh, lower ? ScreenComposition.LOWER : ScreenComposition.Current);
        _UpdatePointer(dx, dy, tap, mouseDown);
        bool usePad = tap && !mouseDown;
        if ((mouseDown || tap) && sc > 0 && ScreenComposition.Map(usePad ? _stylusX : (mx - lx) / sc,
            usePad ? _stylusY : (my - ly) / sc, out var tx, out var ty, lower))
        {
            Hid.TouchX = tx; Hid.TouchY = ty;
            Hid.Touching = true;
        }
        else Hid.Touching = false;
    }

    private static void _UpdatePointer(float dx, float dy, bool tap, bool mouseDown)
    {
        var now = SDL_GetTicks();
        var step = Math.Min(now - _lastInput, MAX_STEP_MS) * STYLUS_SPEED;
        _lastInput = now;
        if (!ScreenComposition.Expand || mouseDown) LcdRenderer.Pointer = POINTER_OFF;
        else if (tap || dx * dx + dy * dy > POINTER_THRESHOLD)
        {
            if (dx * dx + dy * dy > POINTER_THRESHOLD)
            {
                _stylusX = Math.Clamp(_stylusX + dx * step, MIN_X, MAX_X);
                _stylusY = Math.Clamp(_stylusY + dy * step, MIN_Y, MAX_Y);
            }

            LcdRenderer.Pointer = Combine((int)_stylusX, ShiftLeft((int)_stylusY, POINTER_SHIFT));
        }
    }
}
