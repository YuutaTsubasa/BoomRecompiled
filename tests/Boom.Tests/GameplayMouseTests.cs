using System.Buffers.Binary;
using System.Diagnostics;
using Boom.Wiiu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class GameplayMouseTests
{
    private const int SOLO = 0, SECOND = 1, UNASSIGNED = -1;
    private const uint ATTACK = 0x1000, NONE = 0;
    private const byte LEFT = 1, RIGHT = 3;
    private const float REST = 0, FULL = 1, SMALL = 3, LARGE = 500;
    private const int FPS = 30;

    internal static void Embedded()
    {
        const int start = 10, mid = 400, right = 480;
        var cursor = new SDL.SDL_Point { x = start, y = start };
        var center = new SDL.SDL_Point { x = mid, y = mid };
        bool visible = true, focused = false;
        bool Move(int x, int y)
        {
            cursor = new SDL.SDL_Point { x = x, y = y };
            return true;
        }

        var pointer = new EmbeddedPointer(() => focused ? center : null, () => cursor, Move, show => visible = show);
        var mouse = new MouseInput();
        var now = Stopwatch.GetTimestamp();
        mouse.Capture(SOLO, new MouseProfile { Enabled = true }, now);
        Equal(false, pointer.Capture());
        focused = true;
        Equal(true, pointer.Capture());
        Equal(false, visible);
        Move(right, mid);
        Equal(true, pointer.Poll(mouse));
        Equal(mid, cursor.x);
        var (x, y) = (REST, REST);
        mouse.Sample(SOLO, now + Stopwatch.Frequency / FPS, ref x, ref y);
        Equal((FULL, REST), (x, y));
        pointer.Release();
        Equal(start, cursor.x);
        Equal(true, visible);
        Equal(true, pointer.Capture());
        focused = false;
        Move(right, mid);
        Equal(false, pointer.Poll(mouse));
        pointer.Release();
        Equal(right, cursor.x);
        Equal(true, visible);
    }

    internal static void Sample()
    {
        var mouse = new MouseInput();
        var profile = new MouseProfile();
        var now = Stopwatch.GetTimestamp();
        var (x, y) = (REST, REST);
        uint Buttons() => mouse.Sample(SOLO, now, ref x, ref y);

        mouse.Capture(SOLO, profile, now);
        Equal(false, mouse.Active);
        profile.Enabled = true;
        mouse.Capture(UNASSIGNED, profile, now);
        Equal(false, mouse.Active);
        mouse.Capture(SOLO, profile, now);
        Equal(true, mouse.Active);

        void Click()
        {
            mouse.Button(LEFT, ATTACK, true);
            mouse.Button(LEFT, ATTACK, false);
        }

        Click();
        Click();
        Equal(NONE, mouse.Sample(SECOND, now, ref x, ref y));
        Equal(ATTACK, Buttons());
        Equal(NONE, Buttons());
        Equal(ATTACK, Buttons());
        Equal(NONE, Buttons());
        mouse.Button(LEFT, ATTACK, true);
        Equal(ATTACK, Buttons());
        mouse.Button(RIGHT, ATTACK, true);
        mouse.Button(LEFT, ATTACK, false);
        Equal(ATTACK, Buttons());
        mouse.Motion(LARGE, LARGE);
        mouse.Release();
        Equal(NONE, Buttons());
        Equal((REST, REST), (x, y));

        var interval = Stopwatch.Frequency / FPS;
        mouse.Capture(SOLO, profile, now);
        mouse.Motion(SMALL, SMALL);
        now += interval;
        Equal(NONE, Buttons());
        Equal(true, x > REST && y == -x);
        var first = x;
        profile.InvertY = true;
        profile.Adjust(MouseProfile.MAX);
        mouse.Capture(SOLO, profile, now);
        mouse.Motion(SMALL, SMALL);
        now += interval;
        Equal(NONE, Buttons());
        Equal(true, x > first && y == x);
        x = y = REST;
        Equal(NONE, Buttons());
        Equal((REST, REST), (x, y));
        _SecondPlayer(mouse, profile);
    }

    private static void _SecondPlayer(MouseInput mouse, MouseProfile profile)
    {
        const int trigger = 0x64, released = 0x68, rx = 0x74, ry = 0x78, success = 0;
        const uint channel = 0, proAttack = 0x0020, jump = 0x8000, proJump = 0x0010;
        var pads = new Kpad();
        var data = new byte[Kpad.STATUS_SIZE];
        var now = Stopwatch.GetTimestamp();
        mouse.Capture(SECOND, profile, now);
        mouse.Motion(LARGE, REST);
        mouse.Button(LEFT, ATTACK, true);
        mouse.Button(LEFT, ATTACK, false);
        var (x, y) = (REST, FULL);
        Equal(NONE, mouse.Sample(SOLO, now, ref x, ref y));
        Equal((REST, FULL), (x, y));
        pads.Set((int)channel, true, jump, REST, REST, REST, REST);
        Equal(success, pads.Read(channel, data, mouse));
        Equal(proAttack + proJump, BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(trigger)));
        Equal(FULL, BinaryPrimitives.ReadSingleBigEndian(data.AsSpan(rx)));
        Equal(REST, BinaryPrimitives.ReadSingleBigEndian(data.AsSpan(ry)));
        Equal(success, pads.Read(channel, data, mouse));
        Equal(proAttack, BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(released)));
        Equal(NONE, BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(trigger)));
        Equal(REST, BinaryPrimitives.ReadSingleBigEndian(data.AsSpan(rx)));
    }
}
