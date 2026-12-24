using Boom.Remake.Assets;
using SDL;
using static SDL.SDL3;

namespace Boom.Remake.Display;

internal sealed unsafe class AudioVoice : IDisposable
{
    private const int ONE = 1;
    private const int SAMPLE_BYTES = sizeof(short);
    private SDL_AudioStream* _stream;
    private readonly PcmClip _clip;
    private readonly int _loopStart, _loopEnd;
    private short[]? _loopBuffer;
    private int _offset;
    public long Submitted { get; private set; }

    private SDL_AudioStream* Stream
    {
        get
        {
            ObjectDisposedException.ThrowIf(_stream == null, this);
            return _stream;
        }
    }

    public AudioVoice(PcmClip clip, float gain)
    {
        _clip = clip;
        if (clip.Channels <= default(int) || clip.Samples.Length % clip.Channels != default)
            throw new InvalidDataException("Expected complete PCM frames.");
        var frames = clip.Samples.Length / clip.Channels;
        var end = clip.LoopEnd ?? frames;
        if (frames != default || clip.LoopEnd.HasValue || clip.LoopStart != default)
            WaveLoop.Validate(clip.LoopStart, end, frames);
        _loopStart = clip.LoopStart * clip.Channels;
        _loopEnd = end * clip.Channels;
        var spec = new SDL_AudioSpec { format = SDL_AudioFormat.SDL_AUDIO_S16LE, channels = clip.Channels, freq = clip.Rate };
        _stream = SDL_OpenAudioDeviceStream(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK, &spec, null, default);
        if (_stream == null)
            throw new AudioDeviceUnavailable(SDL_GetError());
        SDL_SetAudioStreamGain(_stream, gain);
        SDL_ResumeAudioStreamDevice(_stream);
    }

    public void Trigger(double elapsedSeconds = default)
    {
        SDL_ClearAudioStream(Stream);
        var first = (int)Math.Clamp(elapsedSeconds * _clip.Rate, default, _clip.Samples.Length / _clip.Channels) * _clip.Channels;
        if (first >= _clip.Samples.Length)
            return;
        _Queue(_clip.Samples.AsSpan(first));
        if (!SDL_FlushAudioStream(Stream))
            throw new AudioDeviceUnavailable(SDL_GetError());
    }

    public void SetGain(float gain) => SDL_SetAudioStreamGain(Stream, gain);

    public void TriggerWithGain(float gain)
    {
        SetGain(gain);
        Trigger();
    }

    public void Stop()
    {
        SDL_ClearAudioStream(Stream);
        _offset = default;
    }

    public void StartLoop(double elapsedSeconds)
    {
        Stop();
        var end = _clip.LoopEnd ?? _clip.Samples.Length / _clip.Channels;
        if (end == default)
            return;

        var frame = (long)Math.Max(default(double), elapsedSeconds * _clip.Rate);
        if (frame >= end)
            frame = _clip.LoopStart + (frame - end) % (end - _clip.LoopStart);
        _offset = checked((int)frame) * _clip.Channels;
        Loop();
    }

    public void Loop()
    {
        const int PIECES_PER_SECOND = 4;
        var chunk = _clip.Channels * Math.Max(ONE, _clip.Rate / PIECES_PER_SECOND);
        if (SDL_GetAudioStreamQueued(Stream) >= chunk * SAMPLE_BYTES || _clip.Samples.Length == default)
            return;
        var first = _clip.Samples.AsSpan(_offset, Math.Min(chunk, _loopEnd - _offset));
        if (first.Length == chunk)
        {
            _Queue(first);
            _offset += chunk;
            if (_offset == _loopEnd)
                _offset = _loopStart;
            return;
        }

        _loopBuffer ??= new short[chunk];
        first.CopyTo(_loopBuffer);
        var rest = _loopBuffer.AsSpan(first.Length);
        var period = _loopEnd - _loopStart;
        var seed = Math.Min(rest.Length, period);
        _clip.Samples.AsSpan(_loopStart, seed).CopyTo(rest);
        _Extend(rest, seed);
        _Queue(_loopBuffer);
        _offset = _loopStart + rest.Length % period;
    }

    private static void _Extend(Span<short> samples, int filled)
    {
        if (filled == samples.Length)
            return;

        var count = Math.Min(filled, samples.Length - filled);
        samples[..count].CopyTo(samples[filled..]);
        _Extend(samples, filled + count);
    }

    private void _Queue(ReadOnlySpan<short> samples)
    {
        fixed (short* pcm = samples)
        {
            if (!SDL_PutAudioStreamData(Stream, (nint)pcm, samples.Length * SAMPLE_BYTES))
                throw new AudioDeviceUnavailable(SDL_GetError());
            Submitted += samples.Length;
        }
    }

    public void Dispose()
    {
        if (_stream == null)
            return;

        SDL_DestroyAudioStream(_stream);
        _stream = null;
    }
}

internal sealed class AudioDeviceUnavailable(string? message) : IOException(message);
