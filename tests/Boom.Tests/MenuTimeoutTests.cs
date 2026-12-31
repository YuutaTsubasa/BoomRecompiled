using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class MenuTimeoutTests
{
    private const int SINGLE = 1, DUAL = 2, LARGER = 3;
    private const uint NO_GRACE = 0, COLD_START_MS = 240000;

    internal static void ColdStartup()
    {
        Equal(NO_GRACE, MenuPipe.StartupGrace(false, DUAL));
        Equal(NO_GRACE, MenuPipe.StartupGrace(true, LARGER));
        Equal(COLD_START_MS, MenuPipe.StartupGrace(true, SINGLE));
        Equal(COLD_START_MS, MenuPipe.StartupGrace(true, DUAL));
    }
}
