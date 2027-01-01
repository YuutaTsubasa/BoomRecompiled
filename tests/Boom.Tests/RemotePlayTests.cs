using Boom.Wiiu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class RemotePlayTests
{
    internal static void GuestControllers()
    {
        const string privileged = "80", invalid = "65536", page = "Boom.Remote.html";
        Equal(null, RemotePlay.Start(null, _ => { }));
        Equal(null, RemotePlay.Start(privileged, _ => { }));
        Equal(null, RemotePlay.Start(invalid, _ => { }));
        Equal(true, typeof(RemotePlay).Assembly.GetManifestResourceInfo(page) != null);

        const int start = 10, stale = 310, lost = 2510;
        const byte a = 128, b = 64, plus = 8, up = 127, left = 129, none = 0;
        const uint first = 0x8008, second = 0x4000, allowed = 0x6fffc;
        const int center = 0, high = 1, low = -1;
        var p2 = new RemotePlay.Seat();
        var p3 = new RemotePlay.Seat();
        var one = RemotePad.Decode([plus, a, none, none, none, up, none, none]);
        var two = RemotePad.Decode([none, b, none, none, none, none, left, none]);
        Equal(new RemotePad(first, center, high, center, center), one);
        Equal(new RemotePad(second, center, center, low, center), two);
        Equal(allowed, RemotePad.Decode(Enumerable.Repeat(byte.MaxValue, RemotePad.BYTES).ToArray()).Buttons);

        Equal(null, p2.Poll(false, false, start));
        Equal(false, p2.Join());
        Equal(null, p2.Poll(true, false, start));
        Equal(null, p3.Poll(true, false, start));
        Equal(true, p2.Join());
        Equal(false, p2.Join());
        Equal(true, p3.Join());
        Equal(true, p2.Update(one, start));
        Equal(true, p3.Update(two, start));
        Equal(one, p2.Poll(true, false, start));
        Equal(two, p3.Poll(true, false, start));
        Equal(new RemotePad(), p2.Poll(true, true, start));
        Equal(new RemotePad(), p2.Poll(true, false, stale));
        Equal(new RemotePad(), p2.Poll(true, false, lost));
        p2.Leave();
        Equal(true, p3.Update(two, lost));
        Equal(two, p3.Poll(true, false, lost));
        Equal(true, p2.Join());
        Equal(new RemotePad(), p2.Poll(true, false, lost));
        Equal(true, p2.Update(one, lost));
        Equal(null, p2.Poll(false, false, lost));
        Equal(false, p2.Update(one, lost));
        p3.Leave();
        Equal(new RemotePad(), p3.Poll(true, false, lost));
        Equal(true, p3.Join());
        Equal(true, p3.Update(one, lost));
        Equal(one, p3.Poll(true, false, lost));
    }
}
