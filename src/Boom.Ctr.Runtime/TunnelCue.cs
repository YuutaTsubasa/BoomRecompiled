namespace Boom.Ctr;

internal sealed class TunnelCue(long firstSwap)
{
    private struct Compare(short[] samples, int a, int b) : IPixelVisitor
    {
        internal long Score;

        public void Visit(int i)
        {
            long delta = samples[a + i] - samples[b + i];
            Score += delta * delta;
        }
    }

    private sealed class History
    {
        private readonly short[] _samples = new short[CURRENT + BLOCK];

        internal void Push(short[] samples)
        {
            Array.Copy(_samples, BLOCK, _samples, EMPTY, CURRENT);
            samples.CopyTo(_samples, CURRENT);
        }

        internal void Copy(short[] samples, int lag) =>
            Array.Copy(_samples, CURRENT - lag, samples, EMPTY, BLOCK);

        internal void Blend(short[] samples, int lag, int offset)
        {
            int start = CURRENT - offset - lag;
            IndexRange.Apply(BLOCK, i =>
            {
                samples[i] = (short)((_samples[CURRENT - offset + i] * (END - i) + _samples[start + i] * i) / END);
            });
        }

        internal long Difference(int lag, int offset)
        {
            var compare = new Compare(_samples, CURRENT - offset, CURRENT - offset - lag);
            PixelTraversal.Apply(ref compare, EMPTY, BLOCK);
            return compare.Score;
        }
    }

    private const int EMPTY = 0;
    private const int BLOCK = DspMixer.FRAME_SAMPLES, END = BLOCK - 1;
    private const int MIN_LAG = 480, MAX_LAG = 1120, STEP = 4, CURRENT = MAX_LAG + BLOCK;
    private const int FPS = 30, THRESHOLD = 4, TRACKING = 1, STALL = 15, LOST_CLOCK = 50;
    private const uint ENDING_SAMPLES = 258412;
    private const int ADPCM = 2, SAMPLE_RATE = 24000;
    private readonly History _left = new(), _right = new();
    private int _blocks, _queued, _resume, _idle;
    private long _last;

    internal static bool Matches(uint length, int format, bool stereo, bool looping, bool queued, uint position, float rate) =>
        length == ENDING_SAMPLES && format == ADPCM && !stereo && !looping && !queued && position == 0 &&
        MathF.Round(rate * DspMixer.RATE) == SAMPLE_RATE;

    internal bool Disconnected => _idle >= LOST_CLOCK;
    internal bool Adjusting => _resume != 0;
    internal bool Replaying => _queued >= BLOCK;

    internal void Process(long swap, short[] left, short[] right)
    {
        _idle = swap == _last ? _idle + 1 : EMPTY;
        _last = swap;
        if (Replaying)
        {
            _queued -= BLOCK;
            _left.Copy(left, _queued);
            _right.Copy(right, _queued);
            return;
        }

        _left.Push(left);
        _right.Push(right);
        _blocks++;
        long frames = swap - firstSwap;
        int tolerance = Adjusting ? TRACKING : THRESHOLD;
        if (frames <= THRESHOLD || _blocks < _resume || _idle >= STALL ||
            ((long)_blocks * BLOCK - _queued) * FPS <= (frames + tolerance) * DspMixer.RATE)
        {
            if (_queued == 0) return;

            _left.Copy(left, _queued);
            _right.Copy(right, _queued);
            return;
        }

        int lag = _Match();
        _left.Blend(left, lag, _queued);
        _right.Blend(right, lag, _queued);
        _queued += lag;
        _resume = _blocks + lag / BLOCK + 1;
    }

    private int _Match()
    {
        long best = long.MaxValue;
        int match = MIN_LAG;
        IndexRange.Apply((MAX_LAG - MIN_LAG) / STEP + 1, i =>
        {
            int lag = i * STEP + MIN_LAG;
            long score = _left.Difference(lag, _queued) + _right.Difference(lag, _queued);
            if (score >= best) return;

            best = score;
            match = lag;
        });
        return match;
    }
}
