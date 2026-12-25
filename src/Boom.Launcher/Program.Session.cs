using System.Diagnostics;

namespace Boom.Launcher;

internal static partial class Program
{
    private const string REOPEN = "Close and reopen Boom Recompiled to play again.";

    internal static ProcessStartInfo? PendingGame { get; private set; }
    internal static string? SessionMessage { get; set; }
    internal static bool GameUsed { get; set; }

    internal static string BeginSession()
    {
        PendingGame = null;
        var message = SessionMessage;
        SessionMessage = null;
        return message ?? string.Empty;
    }

    internal static void QueueGame(ProcessStartInfo info)
    {
        if (GameUsed) throw new InvalidOperationException(REOPEN);

        PendingGame = info;
    }
}
