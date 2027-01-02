using Boom.Wiiu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class RemotePadTests
{
    internal static void WireFormat()
    {
        const byte a = 128, b = 64, plus = 8, up = 127, left = 129, none = 0, minimum = 128;
        const uint first = 0x8008, second = 0x4000, allowed = 0x6fffc;
        const int center = 0, high = 1, low = -1;
        byte[] packet = [plus, a, none, none, none, up, none, none];
        var one = new RemotePad(first, center, high, center, center);
        var two = new RemotePad(second, center, center, low, center);
        Equal(one, RemotePad.Decode(packet));
        Equal(two, RemotePad.Decode([none, b, none, none, none, none, left, none]));
        Equal(two, RemotePad.Decode([none, b, none, none, none, none, minimum, none]));
        Equal(allowed, RemotePad.Decode(Enumerable.Repeat(byte.MaxValue, RemotePad.BYTES).ToArray()).Buttons);

        var encoded = new byte[RemotePad.BYTES];
        two.Encode(encoded);
        Equal(two, RemotePad.Decode(encoded));
        one.Encode(encoded);
        Equal(true, encoded.SequenceEqual(packet));
    }
}
