using static BitHelper;
using System.Diagnostics;
using SDL;
using static SDL.SDL3;

namespace Boom.Wiiu.Audio;

internal static unsafe partial class Ax
{
    private sealed class Voice
    {
        public uint Addr, Priority, Callback, Context;
        public bool Running;
        public uint Format, Data, LoopOffset, EndOffset;
        public bool Loop;
        public double Position;
        public float Ratio = UNITY;
        public float Volume = UNITY;
        public float MixL = UNITY, MixR = UNITY;
        public float DrcL, DrcR;
        public bool HasTvMix, HasDrcMix;
        public readonly short[] Coefs = new short[COEFFICIENT_COUNT];
        public int PredScale, Hist1, Hist2;
        public int LoopPredScale, LoopHist1, LoopHist2;
        public int LastSample;
    }

    private const int UNITY = 1, COEFFICIENT_COUNT = 16, OK = 0, PAGE_SIZE = 0x1000, AFFINITY = 2;
    private const int PRIORITY = 1, EMPTY_ARGV = 0, EMPTY_ARGC = 0, STEREO = 2, NO_USER_DATA = 0;
    private const int HEADER_SIZE = 44, HEADER_START = 0, PCM = 1, FORMAT_SIZE = 16, RIFF_SIZE = 36;
    private const int PCM_BITS = 16, PCM_BYTES = 4, INITIAL_COUNT = 0, REPORT_SECONDS = 10;
    private const int FLOAT_BYTES = 4, MAX_FRAMES = 40, MAX_BACKLOG = 50;
    private const int VOICE_SIZE = 0x60, VOICE_ID = 0x00, VOICE_PRIORITY = 0x18, CALLBACK = 0x1C;
    private const int CONTEXT = 0x20, STOPPED = 0, RUNNING = 4, MEM2_BASE = 0x10000000;
    private const int VOLUME_SCALE = 0x8000, LOW_HALF = 0xFFFF, VALID = 1, LOOP_FLAG = 2;
    private const int LOOP_POSITION = 4, END_POSITION = 8, CURRENT_POSITION = 0xC, SAMPLE_DATA = 0x10;
    private const int OFFSETS = 0x30, DISABLED = 0, ENABLED = 1, MAX_RATIO = 8, MIN_RATIO = 0;
    private const int FRACTION = 2, GAMEPAD = 1, MIX_STRIDE = 0x10, REAR_RIGHT = 3, RIGHT = 1;
    private const int REAR_LEFT = 2, LEFT = 0, CENTER = 4, PAD_CHANNELS = 4, TV_CHANNELS = 6;
    private const int SHORT_BYTES = 2, PRED_SCALE = 0x22, HISTORY_FIRST = 0x24, HISTORY_SECOND = 0x26;
    private const int LOOP_HISTORY_FIRST = 2, LOOP_HISTORY_SECOND = 4, PCM_SHIFT = 8, HEADER_NIBBLES = 2;
    private const int FRAME_OFFSET = 15, NIBBLES_PER_BYTE = 2, NIBBLE_MASK = 0xF, NIBBLE_BITS = 4;
    private const int ODD = 1, NIBBLE_RANGE = 16, SIGN_BIT = 8, PRED_MASK = 7, SCALE_SHIFT = 11;
    private const int ROUNDING = 1024, COEFFICIENT_PAIR = 2;
    private const uint INACTIVE = 0u, ACTIVE = 1u, FRAME_MASK = 15u;
    private const string LOOP_FUNCTION = "boom.AxFrameLoop", THREAD_NAME = "AX";
    private const string GAIN_OPTION = "BOOM_AX_GAIN", OUTPUT_LOG = "[ax] audio output 48 kHz stereo";
    private const string DUMP_OPTION = "--audio-dump", DUMP_LOG = "[ax] audio dump written";
    private const string STOP_ACTION = "stop", START_ACTION = "start", MIX_FORMAT = "F2";
    private const string CHANNEL_SEPARATOR = " ";
    private const double MS_PER_SECOND = 1000.0;
    private const float SAMPLE_MAX = 32767f, GAIN_SCALE = 32768f, FRACTION_SCALE = 65536f;

    private static readonly byte[] RIFF = "RIFF"u8.ToArray();
    private static readonly byte[] WAVE = "WAVEfmt "u8.ToArray();
    private static readonly byte[] DATA = "data"u8.ToArray();
    private const string DEVICE_ERROR = "[ax] no audio output: {0}";
    private const string PERF_LOG = "[ax] last 10 s: {0} underruns, longest stall {1:F0} ms, frame callback {2:F0} ms";
    private const string CALLBACK_LOG = "[ax] frame callback 0x{0:X8}";
    private const string VOICE_STATE = "[ax] voice {0:X8} {1} fmt {2:X} ratio {3:F3} loop {4} {5:X}-{6:X} pos {7:X} data {8:X8} vol {9:F2} mix {10:F2}/{11:F2}";
    private const string MIX_LOG = "[ax] voice {0:X8} mix dev {1}: {2}";

    internal const int RATE = 48000;
    private const int FRAME_SAMPLES = 144;
    private const int IDLE_POLL_MS = 1, MAX_PACED_PROCESSORS = 2;
    private const int RENDERER_RATE = 32000;
    private const uint FORMAT_ADPCM = 0x00, FORMAT_PCM16 = 0x0A, FORMAT_PCM8 = 0x19;

    private static readonly object GATE = new();
    private static readonly Dictionary<uint, Voice> VOICES = new();
    private static uint _frameCallback;
    private static bool _init, _threadStarted;
    private static readonly object OUTPUT_GATE = new();
    private static SDL_AudioStream* _stream;
    public static float MasterVolume = UNITY;

    private static Voice? _Find(uint addr) => VOICES.TryGetValue(addr, out var v) ? v : null;

    [Export("snd_core", "AXInit")]
    [Export("snd_core", "AXInitWithParams")]
    public static void Init(Cpu c)
    {
        _init = true;
        _StartThread();
        c.r3 = OK;
    }

    [Export("snd_core", "AXQuit")]
    public static void Quit(Cpu c) { _init = false; c.r3 = OK; }

    [Export("snd_core", "AXIsInit")]
    public static void IsInit(Cpu c) => c.r3 = _init ? ACTIVE : INACTIVE;

    private static void _StartThread()
    {
        lock (GATE)
        {
            if (_threadStarted) return;

            _threadStarted = true;
        }

        var thread = SystemHeap.Alloc(Threads.OS_THREAD_SIZE);
        const uint stackSize = 0x20000;
        var stack = SystemHeap.Alloc(stackSize, PAGE_SIZE);
        Threads.Create(thread, Hle.ThunkAddress(LOOP_FUNCTION), EMPTY_ARGC, EMPTY_ARGV, stack + stackSize, stackSize, PRIORITY, AFFINITY);
        Threads.Get(thread).Name = THREAD_NAME;
        Threads.Resume(thread);
    }

    internal static void CloseOutput()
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
        var spec = new SDL_AudioSpec { format = SDL_AudioFormat.SDL_AUDIO_F32LE, channels = STEREO, freq = RATE };
        _stream = SDL_OpenAudioDeviceStream(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK, &spec, null, NO_USER_DATA);
        if (_stream == null) { Log.Write(string.Format(DEVICE_ERROR, SDL_GetError())); return; }

        if (float.TryParse(Environment.GetEnvironmentVariable(GAIN_OPTION), System.Globalization.CultureInfo.InvariantCulture, out var gain))
            SDL_SetAudioStreamGain(_stream, gain);
        SDL_ResumeAudioStreamDevice(_stream);
        Log.Write(OUTPUT_LOG);
    }

    private static readonly bool VOICE_LOG = Environment.GetEnvironmentVariable("BOOM_AX_LOG") == "1";
    private static readonly int DUMP_SECONDS = int.TryParse(Environment.GetEnvironmentVariable("BOOM_AX_DUMP_SECONDS"), out var ds) ? ds : 90;

    private static BinaryWriter? _dump = _DumpArg();
    private static long _dumpSamples;
    private static BinaryWriter? _DumpArg()
    {
        var a = GameLaunch.Arguments;
        var i = Array.IndexOf(a, DUMP_OPTION);
        if (i < 0) return null;

        var w = new BinaryWriter(File.Create(a[i + 1]));
        w.Write(new byte[HEADER_SIZE]);
        return w;
    }

    private static void _FinishDump()
    {
        var w = _dump!;
        var data = (int)w.BaseStream.Length - HEADER_SIZE;
        w.Seek(HEADER_START, SeekOrigin.Begin);
        w.Write(RIFF); w.Write(RIFF_SIZE + data); w.Write(WAVE); w.Write(FORMAT_SIZE); w.Write((short)PCM); w.Write((short)STEREO);
        w.Write(RATE); w.Write(RATE * PCM_BYTES); w.Write((short)PCM_BYTES); w.Write((short)PCM_BITS); w.Write(DATA); w.Write(data);
        w.Dispose();
        _dump = null;
        Log.Write(DUMP_LOG);
    }

    private const int LEAD_BYTES = RATE * 2 * 4 * 50 / 1000;

    [Export("boom", "AxFrameLoop")]
    public static void FrameLoop(Cpu c)
    {
        var paceIdle = OperatingSystem.IsLinux() && !OperatingSystem.IsAndroid() && Environment.ProcessorCount <= MAX_PACED_PROCESSORS;
        var clock = Stopwatch.StartNew();
        long frames = INITIAL_COUNT;
        var mix = new float[FRAME_SAMPLES * STEREO];

        int underruns = INITIAL_COUNT;
        double worstGap = INITIAL_COUNT, last = INITIAL_COUNT, report = REPORT_SECONDS;
        long callbackTicks = INITIAL_COUNT;
        bool Pump()
        {
            if (Threads.HasExited) return true;

            MenuStartup.WaitIfParked();
            var now = clock.Elapsed.TotalSeconds;
            worstGap = Math.Max(worstGap, now - last);
            last = now;
            if (now >= report)
            {
                Log.Write(string.Format(PERF_LOG, underruns, worstGap * MS_PER_SECOND, callbackTicks * MS_PER_SECOND / Stopwatch.Frequency));
                underruns = INITIAL_COUNT;
                worstGap = INITIAL_COUNT;
                callbackTicks = INITIAL_COUNT;
                report = now + REPORT_SECONDS;
            }

            int count;
            lock (OUTPUT_GATE) count = _FramesDue(clock, ref frames, ref underruns, mix.Length * FLOAT_BYTES);
            if (count <= 0 && paceIdle) Thread.Sleep(IDLE_POLL_MS);
            else _Produce(c, mix, count, ref frames, ref callbackTicks);
            return false;
        }

        EventPump.RunUntil(Pump);
    }

    private static int _FramesDue(Stopwatch clock, ref long frames, ref int underruns, int frameBytes)
    {
        if (_stream == null)
        {
            var due = (long)(clock.Elapsed.TotalSeconds * RATE / FRAME_SAMPLES);
            if (due - frames > MAX_BACKLOG) frames = due - 1;
            return (int)(due - frames);
        }

        var queued = SDL_GetAudioStreamQueued(_stream);
        if (queued == 0 && frames > 0) underruns++;
        return Math.Min(MAX_FRAMES, (LEAD_BYTES - queued + frameBytes - 1) / frameBytes);
    }

    private static void _Produce(Cpu c, float[] mix, int count, ref long frames, ref long callbackTicks)
    {
        if (count <= 0) return;

        frames++;
        _MixFrame(c, mix, ref callbackTicks);
        if (GameOverlay.Muted) Array.Clear(mix);
        else Launcher.AchievementNotice.Sound?.Mix(mix, MasterVolume);
        lock (OUTPUT_GATE)
        {
            if (_stream != null)
                fixed (float* p = mix) SDL_PutAudioStreamData(_stream, (nint)p, mix.Length * FLOAT_BYTES);
        }

        _Produce(c, mix, count - 1, ref frames, ref callbackTicks);
    }

    private static void _MixFrame(Cpu c, float[] mix, ref long callbackTicks)
    {
        var t0 = Stopwatch.GetTimestamp();
        if (_frameCallback != 0)
        {
            Guest.Call(c, _frameCallback);
            Runtime.Music?.Update(c);
        }

        callbackTicks += Stopwatch.GetTimestamp() - t0;
        Array.Clear(mix);
        lock (GATE)
        {
            var voices = VOICES.Values.GetEnumerator();
            _RenderVoices(ref voices, VOICES.Count, mix);
        }

        if (_dump is null || _dumpSamples >= (long)RATE * DUMP_SECONDS) return;

        Array.ForEach(mix, static sample => _dump!.Write((short)Math.Clamp(sample * SAMPLE_MAX, short.MinValue, short.MaxValue)));
        _dumpSamples += FRAME_SAMPLES;
        if (_dumpSamples < (long)RATE * DUMP_SECONDS) return;

        _FinishDump();
    }

    private static void _RenderVoices(ref Dictionary<uint, Voice>.ValueCollection.Enumerator voices, int count, float[] mix)
    {
        const int halves = 2;
        if (count <= 0 || !voices.MoveNext()) return;

        var voice = voices.Current;
        if (voice.Running) _Render(voice, mix);
        var middle = count / halves;
        _RenderVoices(ref voices, middle, mix);
        _RenderVoices(ref voices, count - middle - 1, mix);
    }
}
