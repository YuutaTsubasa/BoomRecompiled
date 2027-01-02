using Boom.Ctr;

namespace Boom.Wiiu;

public static class LanRoom
{
    public const string HOST = "BOOM_LAN_HOST", JOIN = "BOOM_LAN_JOIN", ENABLED = "1";
    public const string PREFIX = "boom-lc-lan-v1";
    public const int CONNECT_MS = 120000, FAILURE = 8;

    public static bool ValidInvite(string? code)
    {
        if (string.IsNullOrEmpty(code) || code.Any(char.IsWhiteSpace)) return false;

        try
        {
            BotNetwork.Read(code, PREFIX);
            return true;
        }
        catch (ArgumentException) { return false; }
    }
}
