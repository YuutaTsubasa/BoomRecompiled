using Boom.Launcher;
using Notice = Boom.Launcher.MenuPipe.Notice;

namespace Boom;

internal static class LiveLink
{
    private const int START = 0, MIN_TIER = 0, MAX_TIER = 3, HALVES = 2;
    private static readonly string? PARTNER = Environment.GetEnvironmentVariable(MenuPipe.PARTNER);
    private static readonly bool GUEST = PARTNER is MenuPipe.LYRIC or MenuPipe.CRYSTAL;
    private static volatile bool _enabled, _waiting, _split, _lyric;
    private static volatile Notice _reply;
    private static ScreenMode? _original;
    internal static bool Split => GUEST || _split;
    internal static bool Blocked => !GUEST && (_waiting || _split);
    internal static bool Active => GUEST || Blocked;
    internal static bool Accepted => _reply == Notice.LinkAccepted;
    internal static bool Back => _reply == Notice.LinkBack;
    internal static bool Aborted => _reply == Notice.LinkAbort;
    internal static int? Progress => _reply is var reply and >= Notice.LinkTier0 and <= Notice.LinkTier3
        ? reply - Notice.LinkTier0 : null;

    internal static bool Begin(int? tier = null)
    {
        if (!GUEST && !_enabled || MenuStartup.Settings == null) return false;

        _lyric = !tier.HasValue;
        _reply = Notice.Cancel;
        _waiting = true;
        if (tier is < MIN_TIER or > MAX_TIER ||
            !MenuStartup.Settings.Send(tier.HasValue ? Notice.LinkTier0 + (byte)tier.Value : Notice.LinkLyric))
        {
            _reply = Notice.LinkAbort;
            _waiting = false;
        }

        return true;
    }

    internal static void Accept() => MenuStartup.Settings?.Send(Notice.LinkAccepted);
    internal static void End()
    {
        if (!Active || Aborted || Back) return;

        MenuStartup.Settings?.Send(Notice.LinkAbort);
    }

    internal static void Receive(Notice notice)
    {
        switch (notice)
        {
            case Notice.LinkEnabled: _enabled = true; break;
            case Notice.LinkQuick: _enabled = false; break;
            case Notice.LinkSplit: _split = true; break;
            case Notice.LinkRestore:
                _waiting = _split = false;
                break;
            case Notice.LinkBack:
            case Notice.LinkAbort:
                _reply = notice;
                _waiting = _split = false;
                break;
            default: _reply = notice; break;
        }
    }

    internal static (int Left, int Width) Bounds(int width, bool split)
    {
        if (!split) return (START, width);

        int half = width / HALVES;
        return (GUEST ? PARTNER == MenuPipe.LYRIC : _lyric) ? (START, half) : (half, width - half);
    }

    internal static void Layout(ScreenMode current, Action<ScreenMode> apply)
    {
        if (Split)
        {
            if (_original.HasValue) return;

            _original = current;
            apply(ScreenMode.Single);
        }
        else if (_original is { } mode)
        {
            apply(mode);
            _original = null;
        }
    }
}
