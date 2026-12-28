using Notice = Boom.Launcher.MenuPipe.Notice;

namespace Boom.Launcher;

internal sealed class LinkExchange(bool lyricFirst, Func<Notice, bool> primary, Func<Notice, bool> partner)
{
    private enum Stage { Waiting, Searching, Receiving, Confirming, Complete, Failed }
    private const int SEARCH_MS = 1500, RESULT_MS = 5000, ACK_MS = 15000;
    private Stage _stage;
    private long _deadline;
    private Notice _progress;
    private bool _started;
    private Func<Notice, bool> Lyric => lyricFirst ? primary : partner;
    private Func<Notice, bool> Crystal => lyricFirst ? partner : primary;
    internal bool Cancelled { get; private set; }
    internal bool Success => _stage == Stage.Complete;

    internal void Receive(bool first, Notice signal, long now)
    {
        if (signal == Notice.LinkBack && _stage is Stage.Waiting or Stage.Searching)
        {
            Cancelled = true;
            _stage = Stage.Failed;
            return;
        }

        if (signal == Notice.LinkAbort)
        {
            if (!Success) _stage = Stage.Failed;
            return;
        }

        bool lyric = first == lyricFirst;
        if (MenuPipe.LinkRequest(signal) && _stage == Stage.Waiting && lyric == (signal == Notice.LinkLyric))
        {
            _Request(first, lyric, signal, now);
            return;
        }

        if (signal != Notice.LinkAccepted) return;

        _Accept(lyric, now);
    }

    private void _Request(bool first, bool lyric, Notice signal, long now)
    {
        if (first == _started) return;

        if (!lyric) _progress = signal;
        _started = true;
        if (first) return;

        _stage = Stage.Searching;
        _deadline = now + SEARCH_MS;
    }

    private void _Accept(bool lyric, long now)
    {
        if (lyric && _stage == Stage.Receiving)
            _stage = Crystal(Notice.LinkAccepted) ? Stage.Confirming : Stage.Failed;
        else if (!lyric && _stage == Stage.Confirming)
        {
            _stage = Stage.Complete;
            _deadline = now + RESULT_MS;
        }
    }

    internal bool Finished(long now)
    {
        if (_stage == Stage.Failed) return true;

        if (_stage == Stage.Waiting || now < _deadline) return false;

        if (_stage != Stage.Searching || !Lyric(_progress)) return true;

        _stage = Stage.Receiving;
        _deadline = now + ACK_MS;
        return false;
    }
}
