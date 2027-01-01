using Boom.Titles.Assets;
using Boom.Titles.Collections;

namespace Boom.Titles;

public sealed class UnlockSound
{
    private sealed class Playback
    {
        internal int Offset;
    }

    private readonly struct Block(float[] cue, int offset, float gain, float[]? floats, short[]? pcm, bool mono) : IPixelVisitor
    {
        public void Visit(int index)
        {
            int i = offset + index;
            var sample = mono ? (cue[i - i % STEREO] + cue[i - i % STEREO + RIGHT]) / STEREO : cue[i];
            float value = sample * gain;
            if (floats != null)
            {
                floats[index] = Math.Clamp(floats[index] + value, -UNITY, UNITY);
                return;
            }

            pcm![index] = (short)Math.Clamp(pcm[index] + MathF.Round(value * PCM_SCALE), short.MinValue, short.MaxValue);
        }
    }

    private const string UI = "/content/Sonic_Crytek/Sounds/sfx_ui.acb", SUCCESS = "player_success_small";
    private const string GLOBAL = "/Audio/Global.fsb", SECRET = "secret_unlock", RAGNIUM = "Ragnium_Collect_4";
    private const int MAX_BANK = 4 * 1024 * 1024, MAX_SECONDS = 3, MAX_RATE = 96000;
    private const int START = 0, MONO = 1, STEREO = 2, RIGHT = 1, STEP = 1;
    private const float PCM_SCALE = 32768f, LYRIC_GAIN = .8f, HANDHELD_GAIN = .23f, UNITY = 1f;
    private const string INVALID = "Invalid achievement sound.";
    private readonly float[] _samples;
    private Playback? _playing;

    public static UnlockSound Lyric(ITitleSource source, int rate, Func<ReadOnlyMemory<byte>, short[]> decode)
    {
        using var disc = GameDisc.Open(source);
        var bank = disc.Find(UI);
        return new(new CueSheet(bank).Decode(disc, bank.Path, SUCCESS, decode), rate, LYRIC_GAIN);
    }

    public static UnlockSound Handheld(ITitleSource source, int rate, bool fire)
    {
        using var disc = GameDisc.Open(source);
        var bank = disc.Find(GLOBAL);
        if (bank.Bytes is <= START or > MAX_BANK) throw new InvalidDataException(INVALID);

        return new(new FsbBank(bank).Decode(fire ? RAGNIUM : SECRET), rate, HANDHELD_GAIN);
    }

    internal UnlockSound(PcmClip clip, int rate, float gain)
    {
        if (clip.Channels is not (MONO or STEREO) || clip.Rate is <= START or > MAX_RATE || rate is <= START or > MAX_RATE ||
            clip.Samples.Length == START || clip.Samples.Length % clip.Channels != START)
            throw new InvalidDataException(INVALID);

        int frames = clip.Samples.Length / clip.Channels;
        if (frames > MAX_SECONDS * clip.Rate) throw new InvalidDataException(INVALID);

        int output = (int)Math.Ceiling(frames * (double)rate / clip.Rate);
        var samples = new float[output * STEREO];
        Sequence.Range(output, frame =>
        {
            double position = frame * (double)clip.Rate / rate;
            int first = (int)position;
            int next = Math.Min(first + STEP, frames - STEP);
            float Sample(int channel) => float.Lerp(clip.Samples[first * clip.Channels + channel],
                clip.Samples[next * clip.Channels + channel], (float)(position - first)) * (gain / PCM_SCALE);

            samples[frame * STEREO] = Sample(START);
            samples[frame * STEREO + RIGHT] = Sample(clip.Channels - STEP);
        });
        _samples = samples;
    }

    public void Play() => Volatile.Write(ref _playing, new Playback());
    public void Stop() => Volatile.Write(ref _playing, null);
    public void Mix(float[] output, float volume) => _Mix(output, null, output.Length, volume, false);
    public void Mix(short[] output, float volume, bool mono) => _Mix(null, output, output.Length, volume, mono);

    private void _Mix(float[]? floats, short[]? pcm, int count, float volume, bool mono)
    {
        var player = Volatile.Read(ref _playing);
        if (player == null) return;

        int length = Math.Min(count, _samples.Length - player.Offset);
        if (volume > START && float.IsFinite(volume))
        {
            var block = new Block(_samples, player.Offset, volume, floats, pcm, mono);
            PixelTraversal.Apply(ref block, START, length);
        }

        player.Offset += length;
        if (player.Offset != _samples.Length) return;

        Interlocked.CompareExchange(ref _playing, null, player);
    }
}
