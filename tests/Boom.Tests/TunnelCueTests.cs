using Boom.Ctr;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class TunnelCueTests
{
    private const int BLOCK = DspMixer.FRAME_SAMPLES, RATE = DspMixer.RATE;
    private const int FIRST = 391, FPS = 30, SLOW = 20, EMPTY = 0;

    internal static void CueSelection()
    {
        const uint ending = 258412, music = 17640, offset = 1;
        const int adpcm = 2, pcm = 1;
        const float rate = 24000f / RATE, other = 32000f / RATE;
        Equal(true, TunnelCue.Matches(ending, adpcm, false, false, false, EMPTY, rate));
        Equal(false, TunnelCue.Matches(music, adpcm, false, true, false, EMPTY, other));
        Equal(false, TunnelCue.Matches(ending, pcm, false, false, false, EMPTY, rate));
        Equal(false, TunnelCue.Matches(ending, adpcm, true, false, false, EMPTY, rate));
        Equal(false, TunnelCue.Matches(ending, adpcm, false, true, false, EMPTY, rate));
        Equal(false, TunnelCue.Matches(ending, adpcm, false, false, true, EMPTY, rate));
        Equal(false, TunnelCue.Matches(ending, adpcm, false, false, false, offset, rate));
        Equal(false, TunnelCue.Matches(ending, adpcm, false, false, false, EMPTY, other));
    }

    internal static void NormalPlayback()
    {
        const int blocks = 2200, hiccup = 100, dropped = 5, missed = 1;
        var normal = new TunnelCue(FIRST);
        var missing = new TunnelCue(FIRST);
        var left = new short[BLOCK];
        var right = new short[BLOCK];
        IndexRange.Apply(blocks, i =>
        {
            short sample = (short)(i + 1);
            Array.Fill(left, sample);
            Array.Fill(right, (short)-sample);
            int frames = i * BLOCK * FPS / RATE;
            normal.Process(FIRST + frames - (i % hiccup < dropped && frames > 0 ? missed : EMPTY), left, right);
            missing.Process(FIRST, left, right);
            Equal(false, normal.Adjusting);
            Equal(false, normal.Replaying);
            Equal(false, missing.Replaying);
            Equal(true, Array.TrueForAll(left, value => value == sample));
            Equal(true, Array.TrueForAll(right, value => value == -sample));
        });
        Equal(false, normal.Disconnected);
        Equal(true, missing.Disconnected);
    }

    internal static void SlowPlayback()
    {
        const int blocks = 1200, frequency = 440, volume = 12000, tolerance = 2;
        const double drift = 0.1;
        var cue = new TunnelCue(FIRST);
        var left = new short[BLOCK];
        var right = new short[BLOCK];
        int decoded = EMPTY, waves = EMPTY, last = EMPTY;
        IndexRange.Apply(blocks, tick =>
        {
            if (!cue.Replaying)
            {
                IndexRange.Apply(BLOCK, i =>
                {
                    left[i] = (short)(volume * Math.Sin(Math.Tau * frequency * decoded++ / RATE));
                    right[i] = (short)-left[i];
                });
            }

            cue.Process(FIRST + tick * BLOCK * SLOW / RATE, left, right);
            IndexRange.Apply(BLOCK, i =>
            {
                Equal(-left[i], (int)right[i]);
                if (last < 0 && left[i] >= 0) waves++;

                last = left[i];
            });
        });
        Equal(true, cue.Adjusting);
        double elapsed = (double)blocks * BLOCK / RATE;
        Equal(true, Math.Abs((double)decoded / RATE - elapsed * SLOW / FPS) < drift);
        Equal(true, Math.Abs(waves / elapsed - frequency) < tolerance);
    }
}
