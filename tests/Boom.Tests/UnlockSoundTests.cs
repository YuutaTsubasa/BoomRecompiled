extern alias TitleLibrary;

using TitleLibrary::Boom.Titles;
using TitleLibrary::Boom.Titles.Assets;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class UnlockSoundTests
{
    private const int START = 0, MONO = 1, STEREO = 2, RATE = 16000, OUTPUT = 32000, END = 2;
    private const float HALF = .5f, UNITY = 1f;
    private const short SAMPLE = 10000, BED = 100, FIRST = 1350, SECOND = 2600;
    private const short POSITIVE = 16384, NEGATIVE = -16384;
    private const int LONG = 4 * RATE, INVALID = 3;

    internal static void OneShot()
    {
        var sound = new UnlockSound(new(RATE, MONO, [START, SAMPLE], START, END), OUTPUT, HALF);
        short[] first = [BED, BED, BED, BED];
        short[] next = [BED, BED, BED, BED, BED, BED];
        sound.Mix(first, HALF, false);
        Equal(true, first.All(x => x == BED));
        sound.Play();
        sound.Mix(first, HALF, false);
        sound.Mix(next, HALF, false);
        Equal(true, first.AsSpan().SequenceEqual([BED, BED, FIRST, FIRST]));
        Equal(true, next.AsSpan().SequenceEqual([SECOND, SECOND, SECOND, SECOND, BED, BED]));
        sound.Mix(first, UNITY, false);
        Equal(true, first.AsSpan().SequenceEqual([BED, BED, FIRST, FIRST]));
    }

    internal static void Stereo()
    {
        var sound = new UnlockSound(new(RATE, STEREO, [POSITIVE, NEGATIVE, NEGATIVE, POSITIVE], START, null), RATE, UNITY);
        float[] frame = [HALF, -HALF];
        sound.Play();
        sound.Mix(frame, UNITY);
        Equal(true, frame.AsSpan().SequenceEqual([UNITY, -UNITY]));
        sound.Stop();
        sound.Mix(frame, UNITY);
        Equal(true, frame.AsSpan().SequenceEqual([UNITY, -UNITY]));
        sound.Play();
        sound.Mix(frame, UNITY);
        Equal(true, frame.AsSpan().SequenceEqual([UNITY, -UNITY]));
        short[] pcm = [short.MinValue, short.MaxValue];
        sound.Mix(pcm, UNITY, false);
        Equal(true, pcm.AsSpan().SequenceEqual([short.MinValue, short.MaxValue]));
        sound.Play();
        sound.Mix(pcm, UNITY, true);
        Equal(true, pcm.AsSpan().SequenceEqual([short.MinValue, short.MaxValue]));
        sound.Mix(frame, START);
        sound.Mix(frame, UNITY);
        Equal(true, frame.AsSpan().SequenceEqual([UNITY, -UNITY]));
    }

    internal static void InvalidClip()
    {
        void Reject(PcmClip clip) => Throws<InvalidDataException>(() => new UnlockSound(clip, OUTPUT, UNITY));
        Reject(new(START, MONO, [SAMPLE], START, null));
        Reject(new(RATE, MONO, [], START, null));
        Reject(new(RATE, INVALID, [SAMPLE], START, null));
        Reject(new(RATE, STEREO, [SAMPLE], START, null));
        Reject(new(RATE, MONO, new short[LONG], START, null));
    }
}
