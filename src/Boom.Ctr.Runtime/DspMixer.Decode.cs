using static BitHelper;
using Boom.Ctr.Gpu;

namespace Boom.Ctr;

public static unsafe partial class DspMixer
{
    private sealed partial class Source
    {
        private bool _Dequeue()
        {
            var accepted = false;
            EventPump.RunUntil(() =>
            {
                if (!_queue.TryDequeue(out var buffer, out _)) return true;

                accepted = _LoadBuffer(buffer);
                return accepted;
            });
            return accepted;
        }

        private static uint _BufferBytes(Buffer buffer)
        {
            const int pcm16 = 1;
            const uint adpcmSamples = 14, adpcmBytes = 8;
            return buffer.Format switch
            {
                0 => buffer.Length * (buffer.Stereo ? PCM16 : PCM8),
                pcm16 => buffer.Length * (buffer.Stereo ? FLOAT_BYTES : PCM16),
                _ => (buffer.Length + adpcmSamples - 1) / adpcmSamples * adpcmBytes
            };
        }

        private bool _LoadBuffer(Buffer b)
        {
            if (b.AdpcmDirty) { _yn1 = b.Yn1; _yn2 = b.Yn2; }

            var bytes = _BufferBytes(b);
            _cur = b;
            _pos = EMPTY;
            _currentId = b.Id;
            _lastId = EMPTY;
            _idDirty = b.FromQueue && !b.HasPlayed;
            var start = b.HasPlayed ? EMPTY : b.PlayPosition;
            if (b.Looping) _queue.Enqueue(new Buffer
            {
                Address = b.Address,
                Length = b.Length,
                AdpcmPs = b.AdpcmPs,
                Yn1 = b.Yn1,
                Yn2 = b.Yn2,
                AdpcmDirty = b.AdpcmDirty,
                Looping = true,
                Id = b.Id,
                Stereo = b.Stereo,
                Format = b.Format,
                FromQueue = b.FromQueue,
                HasPlayed = true,
            }, b.Id);
            if (LOG_VOICES && Interlocked.Increment(ref _logged) <= TRACE_LIMIT)
                Runtime.Log(string.Format(VOICE_TRACE, Index, b.Id, b.Format, (b.Stereo ? STEREO : MONO), b.Address, b.Length, b.Looping, b.FromQueue, _rate, _interp, string.Join(CHANNEL_SEPARATOR, _gain[0].Select(g => g.ToString(RATE_FORMAT))), string.Join(CHANNEL_SEPARATOR, _gain[ACTIVE].Select(g => g.ToString(RATE_FORMAT))), _simpleOn, _biquadOn));
            if (b.Length == 0 || b.Format > SAMPLE_BYTES || !_Readable(Without(b.Address, FORMAT_MASK), bytes)) { _cur = null; return false; }

            const int adpcm = 2;
            Kind = b.Format == adpcm ? Banks.Identify(_coeffs) : AudioKind.Other;

            if (TunnelCue.Matches(b.Length, b.Format, b.Stereo, b.Looping, b.FromQueue, start, _rate) && ScreenComposition.InTunnel)
                _RegisterChannel(this, b);

            if (_pos < start) EventPump.RunUntil(() => _pos >= start || !_Fetch(out _, out _));
            return true;
        }

        private bool _Fetch(out short l, out short r)
        {
            const int adpcmSamples = 14, adpcmBytes = 8, nibbleBits = 4, nibbleSign = 8, nibbleRange = 16;
            const int coefficientsPerPair = 2, samplesPerByte = 2, stereoBytes = 4;
            l = r = EMPTY;
            var b = _cur;
            if (b is null || _pos >= b.Length) return false;

            var va = Pica.ToVirtual(Without(b.Address, FORMAT_MASK));
            var n = _pos;
            switch (b.Format)
            {
                case EMPTY:
                    if (b.Stereo) { l = (short)ShiftLeft(M.R8(va + n * SAMPLE_BYTES), BYTE_BITS); r = (short)ShiftLeft(M.R8(va + n * SAMPLE_BYTES + 1), BYTE_BITS); }
                    else l = r = (short)ShiftLeft(M.R8(va + n), BYTE_BITS);
                    break;
                case ACTIVE:
                    if (b.Stereo) { l = (short)M.R16(va + n * stereoBytes); r = (short)M.R16(va + n * stereoBytes + SAMPLE_BYTES); }
                    else l = r = (short)M.R16(va + n * SAMPLE_BYTES);
                    break;
                default:
                    {
                        var frame = n / adpcmSamples;
                        var k = n % adpcmSamples;
                        if (k == 0)
                        {
                            var header = M.R8(va + frame * adpcmBytes);
                            _adpcmScale = SignedFlag((int)Mask(header, NIBBLE_MASK));
                            var idx = Mask((int)ShiftRight(header, nibbleBits), PREDICTOR_MASK);
                            _coef1 = _coeffs[idx * coefficientsPerPair];
                            _coef2 = _coeffs[idx * coefficientsPerPair + 1];
                        }

                        var data = M.R8(va + frame * adpcmBytes + 1 + k / samplesPerByte);
                        var nibble = (int)(!HasAny(k, ACTIVE) ? ShiftRight(data, nibbleBits) : Mask(data, NIBBLE_MASK));
                        if (nibble >= nibbleSign) nibble -= nibbleRange;
                        var val = ShiftRight(ShiftLeft(nibble * _adpcmScale, FRACTION_BITS) + ROUNDING + _coef1 * _yn1 + _coef2 * _yn2, FRACTION_BITS);
                        val = Math.Clamp(val, -SIGN_BOUNDARY, SAMPLE_MAX);
                        _yn2 = _yn1;
                        _yn1 = val;
                        l = r = (short)val;
                        break;
                    }
            }

            _pos++;
            return true;
        }
    }
}
