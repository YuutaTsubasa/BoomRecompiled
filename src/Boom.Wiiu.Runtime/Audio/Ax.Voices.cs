using static BitHelper;
using System.Diagnostics;
using SDL;
using static SDL.SDL3;

namespace Boom.Wiiu.Audio;

internal static unsafe partial class Ax
{
    private readonly struct VoiceMixer(Voice voice, float[] mix, double step, float gainL, float gainR) : IPixelVisitor
    {
        private const uint SINGLE_SAMPLE = 1;

        public void Visit(int index)
        {
            if (!voice.Running) return;

            var target = voice.Position + step;
            var position = (uint)voice.Position;
            var samples = (uint)target > position ? (uint)target - position : INITIAL_COUNT;
            if (samples == SINGLE_SAMPLE && position <= voice.EndOffset && voice.Format == FORMAT_PCM16)
                voice.LastSample = _ReadPcm16(voice, position);
            else if (samples > 0 && !_Advance(voice, ref position, ref target, samples))
            {
                voice.Running = false;
                M.W32(voice.Addr + RUNNING, STOPPED);
                voice.Position = voice.EndOffset;
                return;
            }

            voice.Position = target;
            mix[index * STEREO] += voice.LastSample * gainL;
            mix[index * STEREO + 1] += voice.LastSample * gainR;
        }
    }

    [Export("snd_core", "AXRegisterFrameCallback")]
    public static void RegisterFrameCallback(Cpu c)
    {
        _frameCallback = c.r3;
        Log.Write(string.Format(CALLBACK_LOG, c.r3));
        c.r3 = OK;
    }

    [Export("snd_core", "AXAcquireVoice")]
    [Export("snd_core", "AXAcquireVoiceEx")]
    public static void AcquireVoice(Cpu c)
    {
        var addr = SystemHeap.Alloc(VOICE_SIZE);
        var v = new Voice { Addr = addr, Priority = c.r3, Callback = c.r4, Context = c.r5 };
        lock (GATE)
        {
            M.W32(addr + VOICE_ID, (uint)VOICES.Count);
            M.W32(addr + VOICE_PRIORITY, c.r3);
            M.W32(addr + CALLBACK, c.r4);
            M.W32(addr + CONTEXT, c.r5);
            VOICES[addr] = v;
        }

        c.r3 = addr;
    }

    [Export("snd_core", "AXFreeVoice")]
    public static void FreeVoice(Cpu c)
    {
        lock (GATE)
        {
            if (VOICES.Remove(c.r3)) M.W32(c.r3 + RUNNING, STOPPED);
        }

        c.r3 = OK;
    }

    [Export("snd_core", "AXVoiceBegin")]
    [Export("snd_core", "AXVoiceEnd")]
    [Export("snd_core", "AXSetVoiceType")]
    [Export("snd_core", "AXSetVoiceLpf")]
    [Export("snd_core", "AXSetVoiceLpfCoefs")]
    [Export("snd_core", "AXSetVoiceBiquad")]
    [Export("snd_core", "AXSetVoiceBiquadCoefs")]
    [Export("snd_core", "AXSetVoiceRmtOn")]
    [Export("snd_core", "AXSetVoiceRmtMix")]
    [Export("snd_core", "AXSetVoiceRmtSrc")]
    [Export("snd_core", "AXSetVoiceRmtIIRCoefs")]
    [Export("snd_core", "AXComputeLpfCoefs")]
    [Export("snd_core", "AXRegisterAuxCallback")]
    [Export("snd_core", "AXSetAuxReturnVolume")]
    [Export("snd_core", "AXSetAuxAReturnVolume")]
    [Export("snd_core", "AXSetAuxBReturnVolume")]
    [Export("snd_core", "AXSetDeviceVolume")]
    [Export("snd_core", "AXSetDeviceRemixMatrix")]
    [Export("snd_core", "AXSetDRCVSMode")]
    [Export("snd_core", "AXSetDRCVSLC")]
    [Export("snd_core", "AXSetDRCVSDownmixBalance")]
    [Export("snd_core", "AXSetDRCVSSpeakerPosition")]
    [Export("snd_core", "AXSetDRCVSSurroundDepth")]
    [Export("snd_core", "AXSetDRCVSSurroundLevelGain")]
    [Export("snd_core", "AXSetVoiceSrcType")]
    [Export("snd_user", "MIXInit")]
    [Export("snd_user", "MIXSetDeviceSoundMode")]
    public static void Ok(Cpu c) => c.r3 = OK;

    [Export("snd_core", "AXGetDRCVSMode")]
    [Export("snd_core", "AXGetDeviceMode")]
    public static void GetMode(Cpu c)
    {
        if (c.r3 >= MEM2_BASE) M.W32(c.r3, OK);
        if (c.r4 >= MEM2_BASE) M.W32(c.r4, OK);
        c.r3 = OK;
    }

    [Export("snd_core", "AXGetMasterVolume")]
    public static void GetMasterVolume(Cpu c) => c.r3 = (uint)(MasterVolume * VOLUME_SCALE);

    [Export("snd_core", "AXSetMasterVolume")]
    public static void SetMasterVolume(Cpu c) { MasterVolume = Mask(c.r3, LOW_HALF) / GAIN_SCALE; c.r3 = OK; }

    [Export("snd_core", "AXGetDeviceFinalOutput")]
    public static void GetDeviceFinalOutput(Cpu c) => c.r3 = OK;

    [Export("snd_core", "AXCheckVoiceOffsets")]
    public static void CheckVoiceOffsets(Cpu c) => c.r3 = VALID;

    [Export("snd_core", "AXSetVoiceState")]
    public static void SetVoiceState(Cpu c)
    {
        lock (GATE)
        {
            if (_Find(c.r3) is { } v)
            {
                var running = HasAny(c.r4, LOW_HALF);
                if (VOICE_LOG && running != v.Running)
                    Log.Write(string.Format(VOICE_STATE, v.Addr, (running ? START_ACTION : STOP_ACTION), v.Format, v.Ratio, v.Loop, v.LoopOffset, v.EndOffset, (uint)v.Position, v.Data, v.Volume, v.MixL, v.MixR));
                v.Running = running;
                M.W32(v.Addr + RUNNING, v.Running ? ACTIVE : INACTIVE);
            }
        }

        c.r3 = OK;
    }

    [Export("snd_core", "AXSetVoiceOffsets")]
    public static void SetVoiceOffsets(Cpu c)
    {
        var o = c.r4;
        lock (GATE)
        {
            if (_Find(c.r3) is { } v)
            {
                v.Format = M.R16(o);
                v.Loop = M.R16(o + LOOP_FLAG) != 0;
                v.LoopOffset = M.R32(o + LOOP_POSITION);
                v.EndOffset = M.R32(o + END_POSITION);
                v.Position = M.R32(o + CURRENT_POSITION);
                v.Data = M.R32(o + SAMPLE_DATA);
                _WriteOffsets(v);
            }
        }

        c.r3 = OK;
    }

    private static void _WriteOffsets(Voice v)
    {
        var o = v.Addr + OFFSETS;
        M.W16(o, (ushort)v.Format);
        M.W16(o + LOOP_FLAG, (ushort)(v.Loop ? ENABLED : DISABLED));
        M.W32(o + LOOP_POSITION, v.LoopOffset);
        M.W32(o + END_POSITION, v.EndOffset);
        M.W32(o + CURRENT_POSITION, (uint)v.Position);
        M.W32(o + SAMPLE_DATA, v.Data);
    }

    [Export("snd_core", "AXGetVoiceOffsets")]
    public static void GetVoiceOffsets(Cpu c)
    {
        var o = c.r4;
        lock (GATE)
        {
            if (_Find(c.r3) is { } v)
            {
                M.W16(o, (ushort)v.Format);
                M.W16(o + LOOP_FLAG, (ushort)(v.Loop ? ENABLED : DISABLED));
                M.W32(o + LOOP_POSITION, v.LoopOffset);
                M.W32(o + END_POSITION, v.EndOffset);
                M.W32(o + CURRENT_POSITION, (uint)v.Position);
                M.W32(o + SAMPLE_DATA, v.Data);
            }
        }

        c.r3 = OK;
    }

    [Export("snd_core", "AXSetVoiceSrcRatio")]
    public static void SetVoiceSrcRatio(Cpu c)
    {
        lock (GATE) if (_Find(c.r3) is { } v) v.Ratio = (float)Math.Clamp(c.f1, MIN_RATIO, MAX_RATIO);
        c.r3 = OK;
    }

    [Export("snd_core", "AXSetVoiceSrc")]
    public static void SetVoiceSrc(Cpu c)
    {
        lock (GATE) if (_Find(c.r3) is { } v) v.Ratio = M.R16(c.r4) + M.R16(c.r4 + FRACTION) / FRACTION_SCALE;
        c.r3 = OK;
    }

    [Export("snd_core", "AXSetVoiceVe")]
    public static void SetVoiceVe(Cpu c)
    {
        lock (GATE) if (_Find(c.r3) is { } v) v.Volume = M.R16(c.r4) / GAIN_SCALE;
        c.r3 = OK;
    }

    [Export("snd_core", "AXSetVoiceDeviceMix")]
    public static void SetVoiceDeviceMix(Cpu c)
    {

        if (c.r5 == 0 && c.r4 is 0 or GAMEPAD) _DeviceMix(c);
        c.r3 = OK;
    }

    private static void _DeviceMix(Cpu c)
    {
        float Ch(int ch) => M.R16(c.r6 + (uint)ch * MIX_STRIDE) / GAIN_SCALE;
        const float fold = 0.7071f;
        float l, r;
        if (c.r4 == 0) { var centre = Ch(CENTER) * fold; l = Ch(LEFT) + centre + Ch(REAR_LEFT) * fold; r = Ch(RIGHT) + centre + Ch(REAR_RIGHT) * fold; }
        else { l = Ch(LEFT) + Ch(REAR_LEFT) * fold; r = Ch(RIGHT) + Ch(REAR_RIGHT) * fold; }

        l = Math.Min(l, UNITY); r = Math.Min(r, UNITY);
        lock (GATE)
            if (_Find(c.r3) is { } v)
            {
                if (c.r4 == 0) { v.MixL = l; v.MixR = r; v.HasTvMix = true; }
                else { v.DrcL = l; v.DrcR = r; v.HasDrcMix = true; }

                if (VOICE_LOG && v.Running == false)
                    Log.Write(string.Format(MIX_LOG, v.Addr, c.r4, string.Join(CHANNEL_SEPARATOR, Enumerable.Range(0, c.r4 == 0 ? TV_CHANNELS : PAD_CHANNELS).Select(i => Ch(i).ToString(MIX_FORMAT)))));
            }
    }

    [Export("snd_core", "AXSetVoiceAdpcm")]
    public static void SetVoiceAdpcm(Cpu c)
    {
        lock (GATE)
            if (_Find(c.r3) is { } v)
            {
                _ReadCoefficients(v, c.r4, COEFFICIENT_COUNT);
                v.PredScale = M.R16(c.r4 + PRED_SCALE);
                v.Hist1 = (short)M.R16(c.r4 + HISTORY_FIRST);
                v.Hist2 = (short)M.R16(c.r4 + HISTORY_SECOND);
            }

        c.r3 = OK;
    }

    [Export("snd_core", "AXSetVoiceAdpcmLoop")]
    public static void SetVoiceAdpcmLoop(Cpu c)
    {
        lock (GATE)
            if (_Find(c.r3) is { } v)
            {
                v.LoopPredScale = M.R16(c.r4);
                v.LoopHist1 = (short)M.R16(c.r4 + LOOP_HISTORY_FIRST);
                v.LoopHist2 = (short)M.R16(c.r4 + LOOP_HISTORY_SECOND);
            }

        c.r3 = OK;
    }

    private static void _ReadCoefficients(Voice voice, uint source, int count)
    {
        if (count <= 0) return;

        var index = count - 1;
        voice.Coefs[index] = (short)M.R16(source + (uint)index * SHORT_BYTES);
        _ReadCoefficients(voice, source, index);
    }

    private static short _ReadPcm16(Voice voice, uint position) =>
        (short)M.R16(voice.Data + position * SHORT_BYTES);

    private static int _Sample(Voice v, ref uint pos)
    {
        switch (v.Format)
        {
            case FORMAT_PCM16: return _ReadPcm16(v, pos);
            case FORMAT_PCM8: return ShiftLeft((sbyte)M.R8(v.Data + pos), PCM_SHIFT);
            default:
            {
                if (Mask(pos, FRAME_OFFSET) < HEADER_NIBBLES)
                {
                    v.PredScale = M.R8(v.Data + Without(pos, FRAME_MASK) / NIBBLES_PER_BYTE);
                    pos = Without(pos, FRAME_MASK) + HEADER_NIBBLES;
                }

                var b = M.R8(v.Data + pos / NIBBLES_PER_BYTE);
                var nibble = !HasAny(pos, ODD) ? ShiftRight(b, NIBBLE_BITS) : Mask(b, NIBBLE_MASK);
                if (nibble >= SIGN_BIT) nibble -= NIBBLE_RANGE;
                var scale = SignedFlag(Mask(v.PredScale, NIBBLE_MASK));
                var idx = Extract(v.PredScale, NIBBLE_BITS, PRED_MASK);
                var s = ShiftRight(ShiftLeft(nibble * scale, SCALE_SHIFT) + v.Coefs[idx * COEFFICIENT_PAIR] * v.Hist1 + v.Coefs[idx * COEFFICIENT_PAIR + 1] * v.Hist2 + ROUNDING, SCALE_SHIFT);
                s = Math.Clamp(s, short.MinValue, short.MaxValue);
                v.Hist2 = v.Hist1;
                v.Hist1 = s;
                return s;
            }
        }
    }

    private static void _Render(Voice v, float[] mix)
    {
        var tv = v.HasTvMix || !v.HasDrcMix;
        var gainL = v.Volume * (tv ? v.MixL : v.DrcL) * MasterVolume / GAIN_SCALE;
        var gainR = v.Volume * (tv ? v.MixR : v.DrcR) * MasterVolume / GAIN_SCALE;

        var step = v.Ratio * (double)RENDERER_RATE / RATE;
        var mixer = new VoiceMixer(v, mix, step, gainL, gainR);
        PixelTraversal.Apply(ref mixer, INITIAL_COUNT, FRAME_SAMPLES);
        _WriteOffsets(v);
    }

    private static bool _Advance(Voice v, ref uint position, ref double target, uint samples)
    {
        const uint halves = 2;
        if (samples == 0 || position >= (uint)target) return true;

        if (position > v.EndOffset)
        {
            if (!v.Loop) return false;

            target = v.LoopOffset + (target - position);
            position = v.LoopOffset;
            if (v.Format == FORMAT_ADPCM)
            {
                v.PredScale = v.LoopPredScale;
                v.Hist1 = v.LoopHist1;
                v.Hist2 = v.LoopHist2;
            }
        }

        var sample = position;
        v.LastSample = _Sample(v, ref sample);
        if (sample != position) target += sample - position;
        position = sample + 1;
        if (position >= (uint)target) return true;

        var middle = samples / halves;
        return _Advance(v, ref position, ref target, middle)
            && _Advance(v, ref position, ref target, samples - middle - 1);
    }
}
