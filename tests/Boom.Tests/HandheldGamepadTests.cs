using Boom.Ctr;
using SDL;
using static SDL.SDL3;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static unsafe class HandheldGamepadTests
{
    internal static void FocusAndReconnect()
    {
        if (!OperatingSystem.IsWindows()) return;

        static bool Background() => SDL_GetHintBoolean(SDL_HINT_JOYSTICK_ALLOW_BACKGROUND_EVENTS, false);
        var original = Background();
        Equal(true, (bool)SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_GAMEPAD));
        try
        {
            using var pads = new HandheldGamepads();
            pads.Update(waiting: true, headless: false, launcherForeground: true);
            Equal(original, Background());
            pads.Update(waiting: false, headless: true, launcherForeground: true);
            Equal(original, Background());
            pads.Update(waiting: false, headless: false, launcherForeground: true);
            Equal(true, Background());
            _Reconnect(pads);
            pads.Update(waiting: false, headless: false, launcherForeground: false);
            Equal(original, Background());
            pads.Update(waiting: false, headless: false, launcherForeground: true);
            _Reconnect(pads);
        }
        finally { SDL_QuitSubSystem(SDL_InitFlags.SDL_INIT_GAMEPAD); }

        Equal(original, Background());
    }

    private static void _Reconnect(HandheldGamepads pads)
    {
        const int connected = 1, disconnected = 0;
        const short center = 0;
        var description = new SDL_VirtualJoystickDesc
        {
            version = (uint)System.Runtime.CompilerServices.Unsafe.SizeOf<SDL_VirtualJoystickDesc>(),
            type = (ushort)SDL_JoystickType.SDL_JOYSTICK_TYPE_GAMEPAD,
            naxes = (ushort)SDL_GamepadAxis.SDL_GAMEPAD_AXIS_COUNT,
            nbuttons = (ushort)SDL_GamepadButton.SDL_GAMEPAD_BUTTON_COUNT
        };
        var id = SDL_AttachVirtualJoystick(&description);
        try
        {
            pads.Add(id);
            pads.Add(id);
            Equal(connected, pads.Handles.Count);
            var pad = (SDL_Gamepad*)pads.Handles.Single();
            var joystick = SDL_GetGamepadJoystick(pad);
            const SDL_GamepadButton button = SDL_GamepadButton.SDL_GAMEPAD_BUTTON_SOUTH;
            const SDL_GamepadAxis axis = SDL_GamepadAxis.SDL_GAMEPAD_AXIS_LEFTX;
            const short right = 24000;
            Equal(true, (bool)SDL_SetJoystickVirtualButton(joystick, (int)button, true));
            Equal(true, (bool)SDL_SetJoystickVirtualAxis(joystick, (int)axis, right));
            SDL_UpdateJoysticks();
            Equal(true, (bool)SDL_GetGamepadButton(pad, button));
            Equal(right, SDL_GetGamepadAxis(pad, axis));
            Equal(true, (bool)SDL_SetJoystickVirtualButton(joystick, (int)button, false));
            Equal(true, (bool)SDL_SetJoystickVirtualAxis(joystick, (int)axis, center));
            SDL_UpdateJoysticks();
            Equal(false, (bool)SDL_GetGamepadButton(pad, button));
            Equal(center, SDL_GetGamepadAxis(pad, axis));
        }
        finally { SDL_DetachVirtualJoystick(id); }

        pads.Remove(id);
        pads.Remove(id);
        pads.Add(id);
        Equal(disconnected, pads.Handles.Count);
    }
}
