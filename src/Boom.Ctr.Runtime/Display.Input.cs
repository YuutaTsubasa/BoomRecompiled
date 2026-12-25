using static BitHelper;
using SDL;
using static SDL.SDL3;

namespace Boom.Ctr;

public static unsafe partial class Display
{
    private struct PadInput(List<nint> pads) : IPixelVisitor
    {
        public uint Buttons;
        public float CircleX, CircleY, DeltaX, DeltaY;
        public bool Tap;

        public void Visit(int index)
        {
            var pad = (SDL_Gamepad*)pads[index];
            Buttons = _PadButtons(pad, Buttons);
            if (SDL_GetGamepadAxis(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFT_TRIGGER) > TRIGGER_MIN) Buttons = Combine(Buttons, ZL);
            if (SDL_GetGamepadAxis(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHT_TRIGGER) > TRIGGER_MIN) Buttons = Combine(Buttons, ZR);
            var ax = SDL_GetGamepadAxis(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTX) / AXIS_MAX;
            var ay = -SDL_GetGamepadAxis(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTY) / AXIS_MAX;
            if (MathF.Abs(ax) > DEAD_ZONE) CircleX = ax;
            if (MathF.Abs(ay) > DEAD_ZONE) CircleY = ay;
            if (!ScreenComposition.Expand) return;

            DeltaX += SDL_GetGamepadAxis(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTX) / AXIS_MAX;
            DeltaY += SDL_GetGamepadAxis(pad, SDL_GamepadAxis.SDL_GAMEPAD_AXIS_RIGHTY) / AXIS_MAX;
            Tap = GameOverlay.Stick(pad, left: true) || Tap;
        }
    }

    private const int TRIGGER_MIN = 16000;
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
        bool P(SDL_GamepadButton x) => SDL_GetGamepadButton(pad, x);
        if (P(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_EAST)) b = Combine(b, A);
        if (P(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_SOUTH)) b = Combine(b, B);
        if (P(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_NORTH)) b = Combine(b, X);
        if (P(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_WEST)) b = Combine(b, Y);
        if (P(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_LEFT_SHOULDER)) b = Combine(b, L);
        if (P(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_RIGHT_SHOULDER)) b = Combine(b, R);
        if (P(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_START)) b = Combine(b, START);
        if (P(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_BACK)) b = Combine(b, SELECT);
        if (P(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_UP)) b = Combine(b, UP);
        if (P(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_DOWN)) b = Combine(b, DOWN);
        if (P(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_LEFT)) b = Combine(b, LEFT);
        if (P(SDL_GamepadButton.SDL_GAMEPAD_BUTTON_DPAD_RIGHT)) b = Combine(b, RIGHT);
        return b;
    }

    private static uint _KeyboardButtons(SDLBool* keys)
    {
        uint b = NO_INPUT;
        bool K(SDL_Scancode s) => keys[(int)s];
        if (K(SDL_Scancode.SDL_SCANCODE_X)) b = Combine(b, A);
        if (K(SDL_Scancode.SDL_SCANCODE_Z)) b = Combine(b, B);
        if (K(SDL_Scancode.SDL_SCANCODE_S)) b = Combine(b, X);
        if (K(SDL_Scancode.SDL_SCANCODE_A)) b = Combine(b, Y);
        if (K(SDL_Scancode.SDL_SCANCODE_Q)) b = Combine(b, L);
        if (K(SDL_Scancode.SDL_SCANCODE_W)) b = Combine(b, R);
        if (K(SDL_Scancode.SDL_SCANCODE_RETURN) || K(SDL_Scancode.SDL_SCANCODE_ESCAPE)) b = Combine(b, START);
        if (K(SDL_Scancode.SDL_SCANCODE_BACKSPACE)) b = Combine(b, SELECT);
        if (K(SDL_Scancode.SDL_SCANCODE_I)) b = Combine(b, UP);
        if (K(SDL_Scancode.SDL_SCANCODE_K)) b = Combine(b, DOWN);
        if (K(SDL_Scancode.SDL_SCANCODE_J)) b = Combine(b, LEFT);
        if (K(SDL_Scancode.SDL_SCANCODE_L)) b = Combine(b, RIGHT);
        return b;
    }

    private static void _ReadInput(List<nint> pads, bool mouseDown)
    {
        int count;
        var keys = SDL_GetKeyboardState(&count);
        bool K(SDL_Scancode s) => keys[(int)s];
        float cx = (K(SDL_Scancode.SDL_SCANCODE_RIGHT) ? PRESSED : IDLE) - (K(SDL_Scancode.SDL_SCANCODE_LEFT) ? PRESSED : IDLE);
        float cy = (K(SDL_Scancode.SDL_SCANCODE_UP) ? PRESSED : IDLE) - (K(SDL_Scancode.SDL_SCANCODE_DOWN) ? PRESSED : IDLE);
        var input = new PadInput(pads) { Buttons = _KeyboardButtons(keys), CircleX = cx, CircleY = cy };
        PixelTraversal.Apply(ref input, FIRST_ITEM, pads.Count);
        Hid.Touching = _Touch(input.DeltaX, input.DeltaY, input.Tap, mouseDown, out var click);
        bool Pressed(uint mask) => HasAny(input.Buttons, mask);
        if (GameOverlay.RoutePause(GameOverlay.NativePause ? ScreenComposition.PauseRow : -1, true, Pressed(UP), Pressed(DOWN),
            input.CircleY, Pressed(A), Pressed(Combine(B, START)), click))
        {
            Hid.Keys = NO_INPUT;
            Hid.SetCircle(IDLE, IDLE);
            Hid.Touching = false;
            return;
        }

        Hid.Keys = MenuStartup.FilterInitialButtons(input.Buttons, Combine(Combine(A, B), START));
        Hid.SetCircle(input.CircleX, input.CircleY);
    }

    private static bool _Touch(float dx, float dy, bool tap, bool mouseDown, out bool click)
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
        click = false;
        if (!(mouseDown || tap) || sc <= 0) return false;

        if (!ScreenComposition.Map(usePad ? _stylusX : (mx - lx) / sc,
            usePad ? _stylusY : (my - ly) / sc, out var tx, out var ty, lower)) return false;

        click = GameOverlay.NativePause && PauseRows.Touch(ScreenComposition.FireAndIce, tx, ref ty, GameOverlay.NAVIGATION.Focused);
        if (click) return false;

        GameOverlay.NAVIGATION.ClearFocus();
        Hid.TouchX = tx;
        Hid.TouchY = ty;
        return true;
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
