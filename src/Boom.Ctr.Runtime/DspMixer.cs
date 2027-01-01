using static BitHelper;
using System.Diagnostics;
using Boom.Ctr.Gpu;
using SDL;
using static SDL.SDL3;

namespace Boom.Ctr;

public static unsafe partial class DspMixer
{
    internal static AudioBanks Banks { get; set; } = new();
    private const int MAIN_BUS = 0, AUX_A = 1, AUX_B = 2;
    private const int CLEAR_QUEUE_BIT = 4, ENABLE_BIT = 16, COEFFICIENT_BIT = 2;
    private const int ACTIVE = 1;
    private const int CHANNELS = 4;
    private const int BUS_COUNT = 3;
    private const int COEFFICIENT_COUNT = 16;
    private const int SAMPLE_BYTES = 2;
    private const int RESET_BIT = 29;
    private const int ENABLE_OFFSET = 160;
    private const int SYNC_BIT = 28;
    private const int SYNC_OFFSET = 162;
    private const int RATE_BIT = 18;
    private const int RATE_OFFSET = 52;
    private const int RATE_LIMIT = 64;
    private const int EMPTY = 0;
    private const int GAIN_BIT = 25;
    private const int FILTER_BIT = 22;
    private const int FILTER_OFFSET = 58;
    private const int BIQUAD_BIT = 23;
    private const int BIQUAD_OFFSET = 60;
    private const int COEFF_A = 62;
    private const int COEFF_B_BIT = 24;
    private const int COEFF_B = 66;
    private const int COEFF_C = 68;
    private const int COEFF_D = 70;
    private const int COEFF_E = 72;
    private const int INTERPOLATION_BIT = 17;
    private const int INTERPOLATION_OFFSET = 56;
    private const int FLAGS_OFFSET = 180;
    private const int BUFFER_BIT = 30;
    private const int POSITION_BIT = 21;
    private const int POSITION_OFFSET = 164;
    private const int LENGTH_OFFSET = 176;
    private const int LOOP_FLAGS_OFFSET = 188;
    private const int ADDRESS_OFFSET = 172;
    private const int PREDICTOR_OFFSET = 182;
    private const int HISTORY_FIRST = 184;
    private const int HISTORY_SECOND = 186;
    private const int BUFFER_ID = 190;
    private const int QUEUE_BIT = 19;
    private const int QUEUE_MASK = 74;
    private const int QUEUE_OFFSET = 76;
    private const int QUEUE_ENTRY_BYTES = 20;
    private const int BYTE_BITS = 8;
    private const int EXTRA_OFFSET = 10;
    private const int BLOCK_BYTES = 12;
    private const int QUEUE_ADPCM_FLAG = 14;
    private const int QUEUE_LOOP_FLAG = 15;
    private const ulong LINEAR_BYTES = 0x0C000000UL;
    private const ulong VRAM_BYTES = 0x600000UL;
    private const uint PCM16 = 2u;
    private const uint PCM8 = 1u;
    private const uint FLOAT_BYTES = 4u;
    private const int SCALE_BITS = 13;
    private const int TRACE_LIMIT = 400;
    private const string STEREO = "stereo";
    private const string MONO = "mono";
    private const string CHANNEL_SEPARATOR = ",";
    private const string RATE_FORMAT = "F2";
    private const string VOICE_TRACE = "[dsp] voice {0} buffer {1} fmt {2} {3} pa 0x{4:X8} len {5} loop {6} queue {7} rate {8:F3} interp {9} gain0 {10} gain1 {11} filt {12}/{13}";
    private const uint FORMAT_MASK = 3u;
    private const int NIBBLE_MASK = 0xF;
    private const int PREDICTOR_MASK = 7;
    private const int FRACTION_BITS = 11;
    private const int ROUNDING = 0x400;
    private const int SIGN_BOUNDARY = 32768;
    private const int SAMPLE_MAX = 32767;
    private const string OUTPUT_UNAVAILABLE = "[dsp] no audio output: {0}";
    private const string OUTPUT_TRACE = "[dsp] audio output 32728 Hz stereo";
    private const string THREAD_NAME = "DSP";
    private const string MIX_ERROR = "[dsp] mixing failed: {0}";
    private const int SEQUENCE_MASK = 0xFFFF;
    private const int SEQUENCE_WRAP = 0xFFFE;
    private const int CONFIG_BYTES = 192;
    private const int COEFFICIENT_BYTES = 32;
    private const int BUS_BYTES = 2560;
    private const int AUX_A_OFFSET = 40;
    private const int AUX_B_BIT = 9;
    private const int AUX_B_OFFSET = 42;
    private const int OUTPUT_FORMAT_BIT = 26;
    private const string DUMP_OPTION = "--audio-dump";
    private const int WAVE_HEADER = 44;
    private const int HEADER_REFRESH_FRAMES = 200;
    private const int DUMP_LIMIT_SECONDS = 300;
    private const string DUMP_SAVED = "[dsp] audio dump written";
    private static readonly byte[] RIFF_SIGNATURE = "RIFF"u8.ToArray();
    private const int RIFF_SIZE = 36;
    private static readonly byte[] WAVE_FORMAT = "WAVEfmt "u8.ToArray();
    private static readonly byte[] DATA_CHUNK = "data"u8.ToArray();
    public const int RATE = 32728, FRAME_SAMPLES = 160, SOURCES = 24;
    private const uint REGION0 = Runtime.DSP_RAM_BASE + 0x50000, REGION1 = Runtime.DSP_RAM_BASE + 0x70000;

    private const uint FRAME_COUNTER = 0x7FFE, SOURCE_CONFIGS = 0x3D24, SOURCE_STATUSES = 0x0D00, ADPCM_COEFFS = 0x4F24,
        DSP_CONFIG = 0x2860, FINAL_SAMPLES = 0x0A80, INTERMEDIATE_MIX = 0x2924;

    private static readonly Source[] VOICES = Enumerable.Range(0, SOURCES).Select(i => new Source { Index = i }).ToArray();
    private static readonly int[][,] MIXES = [new int[FRAME_SAMPLES, 4], new int[FRAME_SAMPLES, 4], new int[FRAME_SAMPLES, 4]];
    private static readonly float[] MIX_VOLUME = [0, 0, 0];
    private static readonly bool[] AUX_ENABLE = [false, false];
    private static ushort _outputFormat = ACTIVE;
    private static readonly short[] FINAL = new short[FRAME_SAMPLES * 2];

    private static readonly object OUTPUT_GATE = new();
    private static SDL_AudioStream* _stream;
    private static Thread? _thread;
    private static volatile bool _running;

    private static uint _D32(uint a) { var v = M.R32(a); return Combine(ShiftLeft(v, COEFFICIENT_COUNT), ShiftRight(v, COEFFICIENT_COUNT)); }
    private static void _WD32(uint a, uint v) => M.W32(a, Combine(ShiftLeft(v, COEFFICIENT_COUNT), ShiftRight(v, COEFFICIENT_COUNT)));
    private static float _F(uint a) => BitConverter.UInt32BitsToSingle(M.R32(a));

    public static void CloseOutput()
    {
        lock (OUTPUT_GATE)
        {
            if (_stream == null) return;

            SDL_DestroyAudioStream(_stream);
            _stream = null;
        }
    }

    public static void OpenOutput()
    {
        lock (OUTPUT_GATE) _OpenOutput();
    }

    private static void _OpenOutput()
    {
        var spec = new SDL_AudioSpec { format = SDL_AudioFormat.SDL_AUDIO_S16LE, channels = SAMPLE_BYTES, freq = RATE };
        _stream = SDL_OpenAudioDeviceStream(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK, &spec, null, EMPTY);
        if (_stream == null) { Runtime.Log(string.Format(OUTPUT_UNAVAILABLE, SDL_GetError())); return; }

        SDL_ResumeAudioStreamDevice(_stream);
        Runtime.Log(OUTPUT_TRACE);
    }

    public static void Start(Action frameDone)
    {
        if (_running) return;

        _tunnelPair = null;
        _running = true;
        _thread = new Thread(() => _Loop(frameDone)) { IsBackground = true, Name = THREAD_NAME, Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    public static void Stop() => _running = false;

    private static void _Loop(Action frameDone)
    {
        var clock = Stopwatch.StartNew();
        long frames = EMPTY;
        EventPump.RunUntil(() =>
        {
            if (!_running || Runtime.Exiting) return true;

            MenuStartup.WaitIfParked();
            var due = (long)(clock.Elapsed.TotalSeconds * RATE / FRAME_SAMPLES);
            if (due - frames > BYTE_BITS) frames = due - 1;
            IndexRange.Apply((int)Math.Max(EMPTY, due - frames), _ =>
            {
                if (!_running) return;

                frames++;
                try { _Tick(); }
                catch (Exception e) { Runtime.Log(string.Format(MIX_ERROR, e.Message)); }

                frameDone();
            });

            Thread.Sleep(ACTIVE);
            return !_running;
        });
    }

    private static (uint Read, uint Write) _Regions()
    {
        var c0 = M.R16(REGION0 + FRAME_COUNTER);
        var c1 = M.R16(REGION1 + FRAME_COUNTER);
        var zero = c0 == SEQUENCE_MASK && c1 != SEQUENCE_WRAP

            ? false

            : c1 == SEQUENCE_MASK && c0 != SEQUENCE_WRAP

                ? true

                : c0 > c1;
        return zero ? (REGION0, REGION1) : (REGION1, REGION0);
    }

    private static void _Tick()
    {
        var (read, write) = _Regions();
        Array.ForEach(MIXES, Array.Clear);
        _firstChannel = null;
        IndexRange.Apply(SOURCES, i =>
        {
            var v = VOICES[i];
            v.Parse(read + SOURCE_CONFIGS + (uint)i * CONFIG_BYTES, read + ADPCM_COEFFS + (uint)i * COEFFICIENT_BYTES);
            if (v.Enabled && _tunnelPair?.Replay(v) != true) v.Generate();
        });

        _tunnelPair?.Process();
        var music = GameOverlay.MusicGain(GameOverlay.DialogueEnabled && VOICES.Any(static voice => voice.Speaking));
        IndexRange.Apply(SOURCES, i =>
        {
            var v = VOICES[i];
            v.WriteStatus(write + SOURCE_STATUSES + (uint)i * BLOCK_BYTES);
            v.MixInto(MIXES[MAIN_BUS], MAIN_BUS, music);
            v.MixInto(MIXES[AUX_A], AUX_A, music);
            v.MixInto(MIXES[AUX_B], AUX_B, music);
        });

        _ParseDspConfig(read + DSP_CONFIG);
        IndexRange.Apply(AUX_ENABLE.Length, bus => _ExchangeAux(read, write, bus));
        IndexRange.Apply(FRAME_SAMPLES, _MixSample);
        var bytes = System.Runtime.InteropServices.MemoryMarshal.AsBytes(FINAL.AsSpan());
        bytes.CopyTo(M.Span(write + FINAL_SAMPLES, bytes.Length));
        _Output();
    }

    private static void _ExchangeAux(uint read, uint write, int bus)
    {
        if (!AUX_ENABLE[bus]) return;

        var baseOffset = INTERMEDIATE_MIX + (uint)bus * BUS_BYTES;
        var mix = MIXES[bus + 1];
        IndexRange.Apply(FRAME_SAMPLES * CHANNELS, index =>
        {
            var frame = index / CHANNELS;
            var ch = index % CHANNELS;
            var offset = baseOffset + (uint)(ch * FRAME_SAMPLES + frame) * FLOAT_BYTES;
            var sent = mix[frame, ch];
            mix[frame, ch] = (int)M.R32(read + offset);
            M.W32(write + offset, (uint)sent);
        });
    }

    private static void _MixSample(int sample)
    {
        const int frontRight = 1, rearLeft = 2, rearRight = 3, stereo = 2;
        float left = EMPTY, right = EMPTY;
        void Sum(int bus)
        {
            var gain = MIX_VOLUME[bus];
            var mix = MIXES[bus];
            if (_outputFormat == 0)
            {
                var mono = gain * (mix[sample, 0] + mix[sample, frontRight] + mix[sample, rearLeft] + mix[sample, rearRight]) / stereo;
                left += mono;
                right += mono;
                return;
            }

            left += gain * (mix[sample, 0] + mix[sample, rearLeft]);
            right += gain * (mix[sample, frontRight] + mix[sample, rearRight]);
        }

        Sum(MAIN_BUS);
        Sum(AUX_A);
        Sum(AUX_B);
        FINAL[sample * stereo] = (short)Math.Clamp((int)left, -SIGN_BOUNDARY, SAMPLE_MAX);
        FINAL[sample * stereo + 1] = (short)Math.Clamp((int)right, -SIGN_BOUNDARY, SAMPLE_MAX);
    }

    private static void _ParseDspConfig(uint a)
    {
        var dirty = M.R32(a);
        if (dirty == 0) return;

        const int auxEnable = 8, secondAux = 1, masterVolume = 16, auxVolumeA = 24, auxVolumeB = 25;
        const int masterOffset = 4, volumeOffsetA = 8, volumeOffsetB = 12, outputOffset = 22;
        if (HasAny(dirty, Flag(auxEnable))) AUX_ENABLE[0] = M.R16(a + AUX_A_OFFSET) != 0;
        if (HasAny(dirty, Flag(AUX_B_BIT))) AUX_ENABLE[secondAux] = M.R16(a + AUX_B_OFFSET) != 0;
        if (HasAny(dirty, Flag(masterVolume))) MIX_VOLUME[MAIN_BUS] = _F(a + masterOffset);
        if (HasAny(dirty, Flag(auxVolumeA))) MIX_VOLUME[AUX_A] = _F(a + volumeOffsetA);
        if (HasAny(dirty, Flag(auxVolumeB))) MIX_VOLUME[AUX_B] = _F(a + volumeOffsetB);
        if (HasAny(dirty, Flag(OUTPUT_FORMAT_BIT))) _outputFormat = (ushort)M.R16(a + outputOffset);
        M.W32(a, EMPTY);
    }

    private static BinaryWriter? _dump = _DumpArg();
    private static long _dumpSamples;
    private static BinaryWriter? _DumpArg()
    {
        var a = GameLaunch.Arguments;
        var i = Array.IndexOf(a, DUMP_OPTION);
        if (i < 0 || i + 1 >= a.Length) return null;

        var w = new BinaryWriter(File.Create(a[i + 1]));
        w.Write(new byte[WAVE_HEADER]);
        return w;
    }

    private static void _Output()
    {
        if (_dump is not null)
        {
            _dump.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(FINAL.AsSpan()));
            _dumpSamples += FRAME_SAMPLES;
            if (_dumpSamples % (FRAME_SAMPLES * HEADER_REFRESH_FRAMES) == 0) _WriteHeader(_dump, keepOpen: true);
            if (_dumpSamples >= RATE * DUMP_LIMIT_SECONDS) FinishDump();
        }

        lock (OUTPUT_GATE) _QueueAudio();
    }

    private static void _QueueAudio()
    {
        if (_stream == null) return;

        const int queueDivisor = 10;
        if (SDL_GetAudioStreamQueued(_stream) >= RATE * CHANNELS / queueDivisor) return;

        if (GameOverlay.Muted) Array.Clear(FINAL);
        else Launcher.AchievementNotice.Sound?.Mix(FINAL, MIX_VOLUME[MAIN_BUS], _outputFormat == EMPTY);
        fixed (short* p = FINAL) SDL_PutAudioStreamData(_stream, (nint)p, FINAL.Length * SAMPLE_BYTES);
    }

    public static void FinishDump()
    {
        var w = _dump;
        if (w is null) return;

        _dump = null;
        _WriteHeader(w, keepOpen: false);
        Runtime.Log(DUMP_SAVED);
    }

    private static void _WriteHeader(BinaryWriter w, bool keepOpen)
    {
        var data = (int)w.BaseStream.Length - WAVE_HEADER;
        w.Seek(EMPTY, SeekOrigin.Begin);
        w.Write(RIFF_SIGNATURE); w.Write(RIFF_SIZE + data); w.Write(WAVE_FORMAT); w.Write(COEFFICIENT_COUNT); w.Write((short)ACTIVE); w.Write((short)SAMPLE_BYTES);
        w.Write(RATE); w.Write(RATE * CHANNELS); w.Write((short)CHANNELS); w.Write((short)COEFFICIENT_COUNT); w.Write(DATA_CHUNK); w.Write(data);
        if (keepOpen) { w.Seek(EMPTY, SeekOrigin.End); w.Flush(); }
        else w.Dispose();
    }

    private static readonly bool LOG_VOICES = Environment.GetEnvironmentVariable("BOOM_DSP_LOG") == "1";
    private static int _logged;
}
