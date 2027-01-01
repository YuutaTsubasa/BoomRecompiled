using static BitHelper;
using System.Diagnostics;
using Boom.Ctr.Gpu;
using SDL;
using static SDL.SDL3;

namespace Boom.Ctr;

public static unsafe partial class DspMixer
{
    private sealed class Buffer
    {
        public uint Address, Length, PlayPosition;
        public ushort AdpcmPs, Id;
        public short Yn1, Yn2;
        public bool AdpcmDirty, Looping, FromQueue, HasPlayed, Stereo;
        public int Format;
    }

    private sealed partial class Source
    {
        private struct Resample(Source source) : IPixelVisitor
        {
            private bool _ended;

            public void Visit(int i)
            {
                if (_ended) return;

                _ended = !source._GenerateSample(i);
            }
        }
        public int Index;
        public bool Enabled;
        private ushort _sync, _currentId, _lastId;
        private bool _idDirty;
        private float _rate = ACTIVE;
        private int _interp;
        private int _format;
        private bool _stereo;
        private readonly float[][] _gain = [new float[CHANNELS], new float[CHANNELS], new float[CHANNELS]];
        private readonly float[][] _rampStart = [new float[CHANNELS], new float[CHANNELS], new float[CHANNELS]];
        private readonly bool[] _rampActive = new bool[BUS_COUNT];
        private readonly short[] _coeffs = new short[COEFFICIENT_COUNT];
        private readonly PriorityQueue<Buffer, ushort> _queue = new();
        private bool _simpleOn, _biquadOn;
        private int _sb0, _sa1, _ba2, _ba1, _bb2, _bb1, _bb0;
        private readonly int[] _sy1 = new int[SAMPLE_BYTES], _bx1 = new int[SAMPLE_BYTES], _bx2 = new int[SAMPLE_BYTES], _by1 = new int[SAMPLE_BYTES], _by2 = new int[SAMPLE_BYTES];

        private Buffer? _cur;
        private uint _pos;
        private int _yn1, _yn2;
        private int _adpcmScale, _coef1, _coef2;

        private short _x0L, _x0R, _x1L, _x1R;
        private double _frac;
        private readonly short[] _frameL = new short[FRAME_SAMPLES], _frameR = new short[FRAME_SAMPLES];

        public void Parse(uint c, uint coeffs)
        {
            var dirty = M.R32(c);
            if (dirty == 0) return;

            bool D(int bit) => HasAny(dirty, Flag(bit));
            if (D(RESET_BIT)) _Reset();
            if (D(CLEAR_QUEUE_BIT)) _queue.Clear();
            if (D(ENABLE_BIT)) Enabled = M.R8(c + ENABLE_OFFSET) != 0;
            if (D(SYNC_BIT)) _sync = (ushort)M.R16(c + SYNC_OFFSET);
            if (D(RATE_BIT)) { _rate = _F(c + RATE_OFFSET); if (!(_rate > 0) || _rate > RATE_LIMIT) _rate = ACTIVE; }

            if (D(COEFFICIENT_BIT))
                M.Span(coeffs, COEFFICIENT_BYTES).CopyTo(System.Runtime.InteropServices.MemoryMarshal.AsBytes(_coeffs.AsSpan()));
            if (D(GAIN_BIT)) _UpdateGain(c, MAIN_BUS);
            if (D(GAIN_BIT + 1)) _UpdateGain(c, AUX_A);
            if (D(GAIN_BIT + AUX_B)) _UpdateGain(c, AUX_B);

            _ParseFilters(c, dirty);
            _ParseBuffer(c, dirty);
            M.W32(c, EMPTY);
        }

        private void _UpdateGain(uint address, int bus)
        {
            const int gainStart = 4, gainBytes = 16;
            Array.Copy(_gain[bus], _rampStart[bus], CHANNELS);
            _rampActive[bus] = true;
            var from = address + gainStart + (uint)bus * gainBytes;
            M.Span(from, gainBytes).CopyTo(System.Runtime.InteropServices.MemoryMarshal.AsBytes(_gain[bus].AsSpan()));
        }

        private void _ParseFilters(uint c, uint dirty)
        {
            bool D(int bit) => HasAny(dirty, Flag(bit));
            if (D(FILTER_BIT)) { var f = M.R16(c + FILTER_OFFSET); _simpleOn = HasAny(f, ACTIVE); _biquadOn = HasAny(f, SAMPLE_BYTES); }

            if (D(BIQUAD_BIT)) { _sb0 = (short)M.R16(c + BIQUAD_OFFSET); _sa1 = (short)M.R16(c + COEFF_A); _sy1[0] = _sy1[ACTIVE] = EMPTY; }

            if (!D(COEFF_B_BIT)) return;

            _ba2 = (short)M.R16(c + BIQUAD_A2_OFFSET); _ba1 = (short)M.R16(c + COEFF_B); _bb2 = (short)M.R16(c + COEFF_C);
            _bb1 = (short)M.R16(c + COEFF_D); _bb0 = (short)M.R16(c + COEFF_E);
            Array.Clear(_bx1); Array.Clear(_bx2); Array.Clear(_by1); Array.Clear(_by2);
        }

        private const int BIQUAD_A2_OFFSET = 64;
        private const int QUEUE_ID_OFFSET = 16, QUEUE_LENGTH_OFFSET = 4;

        private void _ParseBuffer(uint c, uint dirty)
        {
            bool D(int bit) => HasAny(dirty, Flag(bit));
            if (D(INTERPOLATION_BIT)) _interp = (int)M.R8(c + INTERPOLATION_OFFSET);
            var flags1 = M.R16(c + FLAGS_OFFSET);
            if (D(EMPTY) || D(BUFFER_BIT)) _format = (int)Extract(flags1, SAMPLE_BYTES, BUS_COUNT);
            if (D(ACTIVE) || D(BUFFER_BIT)) _stereo = Mask(flags1, BUS_COUNT) == SAMPLE_BYTES;
            var playPosition = D(POSITION_BIT) ? _D32(c + POSITION_OFFSET) : EMPTY;
            if (D(BUFFER_BIT) && (int)_D32(c + LENGTH_OFFSET) >= 0)
            {
                var flags2 = M.R16(c + LOOP_FLAGS_OFFSET);
                _queue.Enqueue(new Buffer
                {
                    Address = _D32(c + ADDRESS_OFFSET),
                    Length = _D32(c + LENGTH_OFFSET),
                    AdpcmPs = (ushort)M.R16(c + PREDICTOR_OFFSET),
                    Yn1 = (short)M.R16(c + HISTORY_FIRST),
                    Yn2 = (short)M.R16(c + HISTORY_SECOND),
                    AdpcmDirty = HasAny(flags2, ACTIVE),
                    Looping = HasAny(flags2, SAMPLE_BYTES),
                    Id = (ushort)M.R16(c + BUFFER_ID),
                    Stereo = _stereo,
                    Format = _format,
                    PlayPosition = playPosition,
                }, (ushort)M.R16(c + BUFFER_ID));
            }

            if (!D(QUEUE_BIT)) return;

            var which = M.R16(c + QUEUE_MASK);
            const int queueSlots = 4;
            IndexRange.Apply(queueSlots, i =>
            {
                if (!HasAny(which, Flag(i))) return;

                var b = c + QUEUE_OFFSET + (uint)i * QUEUE_ENTRY_BYTES;
                if ((int)_D32(b + QUEUE_LENGTH_OFFSET) < 0) return;

                var id = (ushort)M.R16(b + QUEUE_ID_OFFSET);
                _queue.Enqueue(new Buffer
                {
                    Address = _D32(b),
                    Length = _D32(b + QUEUE_LENGTH_OFFSET),
                    AdpcmPs = (ushort)M.R16(b + BYTE_BITS),
                    Yn1 = (short)M.R16(b + EXTRA_OFFSET),
                    Yn2 = (short)M.R16(b + BLOCK_BYTES),
                    AdpcmDirty = M.R8(b + QUEUE_ADPCM_FLAG) != 0,
                    Looping = M.R8(b + QUEUE_LOOP_FLAG) != 0,
                    Id = id,
                    Stereo = _stereo,
                    Format = _format,
                    FromQueue = true,
                }, id);
            });

            M.W16(c + QUEUE_MASK, EMPTY);
        }

        private void _Reset()
        {
            Enabled = false; _sync = EMPTY; _currentId = _lastId = EMPTY; _idDirty = false; _rate = ACTIVE; _interp = EMPTY;
            _format = EMPTY; _stereo = false; _queue.Clear(); _cur = null; _pos = EMPTY; _frac = EMPTY;
            _x0L = _x0R = _x1L = _x1R = EMPTY; _yn1 = _yn2 = EMPTY;
            Array.ForEach(_gain, Array.Clear);
            Array.ForEach(_rampStart, Array.Clear);
            Array.Clear(_rampActive); Array.Clear(_frameL); Array.Clear(_frameR);
            _simpleOn = _biquadOn = false;
        }

        private static bool _Readable(uint pa, uint bytes)
        {
            var va = Pica.ToVirtual(pa);
            return va >= Runtime.LINEAR_HEAP_BASE && va + (ulong)bytes <= Runtime.LINEAR_HEAP_BASE + LINEAR_BYTES
                || va >= Runtime.VRAM_BASE && va + (ulong)bytes <= Runtime.VRAM_BASE + VRAM_BYTES;
        }

        public void Generate()
        {
            Array.Clear(_frameL);
            Array.Clear(_frameR);
            if (_cur is null || _pos >= _cur.Length)
            {
                if (!_Dequeue())
                {
                    Enabled = false;
                    _idDirty = true;
                    _lastId = _currentId;
                    _currentId = EMPTY;
                    _cur = null;
                    return;
                }
            }

            var frame = new Resample(this);
            PixelTraversal.Apply(ref frame, EMPTY, FRAME_SAMPLES);
            _Filter();
        }

        private bool _GenerateSample(int i)
        {
            const int noInterpolation = 2;
            if (_interp == noInterpolation) { _frameL[i] = _x0L; _frameR[i] = _x0R; }
            else
            {
                _frameL[i] = (short)(_x0L + (_x1L - _x0L) * _frac);
                _frameR[i] = (short)(_x0R + (_x1R - _x0R) * _frac);
            }

            _frac += _rate;
            return _Advance();
        }

        private bool _Advance()
        {
            if (_frac < ACTIVE) return true;

            _frac -= ACTIVE;
            _x0L = _x1L;
            _x0R = _x1R;
            if (!_Fetch(out _x1L, out _x1R) && !_NextSample())
            {
                _x1L = _x1R = EMPTY;
                _frac = EMPTY;
                return false;
            }

            return _Advance();
        }

        private bool _NextSample()
        {
            var found = false;
            EventPump.RunUntil(() =>
            {
                if (!_Dequeue()) return true;

                found = _Fetch(out _x1L, out _x1R);
                return found;
            });
            return found;
        }

        private void _Filter()
        {
            if (!_simpleOn && !_biquadOn) return;

            IndexRange.Apply(FRAME_SAMPLES, i =>
            {
                _FilterSample(i, EMPTY);
                _FilterSample(i, ACTIVE);
            });
        }

        private void _FilterSample(int i, int ch)
        {
            const int simpleShift = 15, biquadShift = 14;
            var f = ch == 0 ? _frameL : _frameR;
            int x = f[i];
            if (_simpleOn)
            {
                x = Math.Clamp(ShiftRight(_sb0 * x + _sa1 * _sy1[ch], simpleShift), -SIGN_BOUNDARY, SAMPLE_MAX);
                _sy1[ch] = x;
            }

            if (_biquadOn)
            {
                var y = Math.Clamp(ShiftRight(_bb0 * x + _bb1 * _bx1[ch] + _bb2 * _bx2[ch] + _ba1 * _by1[ch] + _ba2 * _by2[ch], biquadShift), -SIGN_BOUNDARY, SAMPLE_MAX);
                _bx2[ch] = _bx1[ch]; _bx1[ch] = x; _by2[ch] = _by1[ch]; _by1[ch] = y;
                x = y;
            }

            f[i] = (short)x;
        }

        public void WriteStatus(uint s)
        {
            M.W8(s, (byte)(Enabled ? ACTIVE : EMPTY));
            M.W8(s + 1, (byte)(_idDirty ? ACTIVE : EMPTY));
            _idDirty = false;
            M.W16(s + SAMPLE_BYTES, _sync);
            _WD32(s + CHANNELS, _pos);
            M.W16(s + BYTE_BITS, _currentId);
            M.W16(s + EXTRA_OFFSET, _lastId);
        }

        internal AudioKind Kind { get; private set; }
        internal bool Speaking => Enabled && Kind == AudioKind.Voice && _gain[MAIN_BUS].Any(level => level > EMPTY);

        public void MixInto(int[,] dest, int mix, float music)
        {
            var gains = _gain[mix];
            if (!Enabled)
            {
                Array.Copy(gains, _rampStart[mix], CHANNELS);
                _rampActive[mix] = false;
                return;
            }

            var scale = Kind == AudioKind.Music ? music : ACTIVE;
            var ramp = _rampActive[mix];
            var start = _rampStart[mix];
            IndexRange.Apply(FRAME_SAMPLES, s =>
            {
                var p = s / (float)(FRAME_SAMPLES - 1);
                float G(int k) => scale * (ramp ? start[k] + (gains[k] - start[k]) * p : gains[k]);
                dest[s, 0] += (int)(G(EMPTY) * _frameL[s]);
                dest[s, ACTIVE] += (int)(G(ACTIVE) * _frameR[s]);
                dest[s, SAMPLE_BYTES] += (int)(G(SAMPLE_BYTES) * _frameL[s]);
                dest[s, BUS_COUNT] += (int)(G(BUS_COUNT) * _frameR[s]);
            });

            if (!ramp) return;

            Array.Copy(gains, start, CHANNELS);
            _rampActive[mix] = false;
        }
    }
}
