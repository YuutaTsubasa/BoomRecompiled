using Boom.Wiiu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class LanSessionTests
{
    internal static void InvalidOptions()
    {
        const string publicAddress = "203.0.113.1:27316", invalid = "not an invitation";
        using var neither = new LanSession(null, null);
        using var both = new LanSession(LanRoom.ENABLED, invalid);
        using var host = new LanSession(publicAddress, null);
        using var guest = new LanSession(null, invalid);
        Throws<InvalidOperationException>(() => neither.Connect());
        Throws<InvalidOperationException>(() => both.Connect());
        Throws<ArgumentException>(() => host.Connect());
        Throws<ArgumentException>(() => guest.Connect());
        Equal(null, host.TakeInvitation());
    }
}
