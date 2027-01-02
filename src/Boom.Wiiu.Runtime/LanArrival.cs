namespace Boom.Wiiu;

internal sealed class LanArrival
{
    private enum Stage { Comparing, Loading, Paired }
    private const int WAIT_MS = 150000;
    private const byte LOADING = 0, READY = 1;
    private const string INVALID = "Missing LAN arrival signal.";
    private const string ARRIVED = "[lan-arrival] swap={0} tick={1}";
    private Stage _stage;
    private long _deadline;
    private int _skipped;

    internal int? Tick(int swap, bool observed, Stream stream, Action<string> log)
    {
        if (_stage == Stage.Paired) return swap - _skipped;

        if (_stage == Stage.Loading)
        {
            if (Environment.TickCount64 >= _deadline) throw new TimeoutException(INVALID);

            if (!observed) return _Skip();

            stream.WriteByte(READY);
        }
        else
        {
            var peer = _Signal(stream, observed);
            if (!observed && peer == LOADING) return swap;

            if (!observed)
            {
                _stage = Stage.Loading;
                _deadline = Environment.TickCount64 + WAIT_MS;
                return _Skip();
            }

            if (peer == LOADING) _Wait(stream);
        }

        _stage = Stage.Paired;
        var tick = swap - _skipped;
        log(string.Format(System.Globalization.CultureInfo.InvariantCulture, ARRIVED, swap, tick));
        return tick;
    }

    private int? _Skip()
    {
        _skipped++;
        return null;
    }

    private static int _Signal(Stream stream, bool observed)
    {
        stream.WriteByte(observed ? READY : LOADING);
        return _Read(stream);
    }

    private static int _Read(Stream stream)
    {
        var signal = stream.ReadByte();
        return signal is READY or LOADING ? signal : throw new InvalidDataException(INVALID);
    }

    private static void _Wait(Stream stream)
    {
        var previous = stream.ReadTimeout;
        try
        {
            stream.ReadTimeout = WAIT_MS;
            if (_Read(stream) != READY) throw new InvalidDataException(INVALID);
        }
        finally { stream.ReadTimeout = previous; }
    }
}
