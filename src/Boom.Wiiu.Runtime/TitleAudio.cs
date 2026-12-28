using System.Buffers.Binary;

namespace Boom.Wiiu;

internal static class TitleAudio
{
    private readonly record struct Header(uint Length, int Frames, int Delay, int Padding);

    private const int CHANNELS = 2, BLOCKS = 8, SAMPLES = 128, FRAME_SAMPLES = BLOCKS * SAMPLES;
    private const int MIN_HEADER = 24, MAX_INPUT = 8 * 1024 * 1024, MAX_FRAMES = 8192;
    private const int HEADER_LENGTH = 6, FORMAT = 8, CHANNEL_COUNT = 12, FRAME_COUNT = 16, DELAY = 20, PADDING = 22;
    private const int RIGHT_CHANNEL = 1, PCM_SCALE = 32768;
    private const uint WORK_BYTES = 65536, ALIGNMENT = 128, BIT_READER_PADDING = 4096;
    private const uint FLOAT_BYTES = sizeof(float), WORD_BYTES = sizeof(uint), PLANE_BYTES = SAMPLES * FLOAT_BYTES;
    private const uint NO_DECODER = 0, DEFAULT_OPTIONS = 0;
    private const string INITIALIZE = "HCADecoder_Initialize", CREATE = "HCADecoder_Create";
    private const string DECODE_HEADER = "HCADecoder_DecodeHeader", SET_FRAME = "HCADecoder_SetFrameData";
    private const string DECODE_BLOCK = "HCADecoder_DecodeBlockFloat32";
    private const string DESTROY = "HCADecoder_Destroy", FINALIZE = "HCADecoder_Finalize";
    private const string INIT_STEP = "initialize", CREATE_STEP = "create", HEADER_STEP = "header";
    private const string FRAME_STEP = "frame", BLOCK_STEP = "block";
    private static readonly byte[] HCA = "HCA\0"u8.ToArray();
    private static readonly byte[] FMT = "fmt\0"u8.ToArray();

    public static short[] Decode(Cpu cpu, IReadOnlyDictionary<string, uint> symbols, ReadOnlySpan<byte> data)
    {
        var header = _ReadHeader(data);
        uint length = (uint)data.Length;
        var source = SystemHeap.Alloc(length + BIT_READER_PADDING, ALIGNMENT);
        data.CopyTo(M.Span(source, data.Length));
        var work = SystemHeap.Alloc(WORK_BYTES, ALIGNMENT);
        var result = SystemHeap.Alloc(WORD_BYTES);
        var setFrame = symbols[SET_FRAME];
        var decode = symbols[DECODE_BLOCK];

        _Check(Guest.Call(cpu, symbols[INITIALIZE]), INIT_STEP);
        uint decoder = NO_DECODER;
        try
        {
            _Check(Guest.Call(cpu, symbols[CREATE], CHANNELS, DEFAULT_OPTIONS, work, WORK_BYTES, result), CREATE_STEP);
            var handle = M.R32(result);
            if (handle < work || handle >= work + WORK_BYTES)
                throw new InvalidDataException("Invalid HCA decoder handle.");

            decoder = handle;
            _Check(Guest.Call(cpu, symbols[DECODE_HEADER], decoder, source, length, DEFAULT_OPTIONS, DEFAULT_OPTIONS, result), HEADER_STEP);
            if (M.R32(result) != header.Length) throw new InvalidDataException("Unexpected HCA header length.");

            return _DecodeFrames(cpu, header, decoder, source, length, result, setFrame, decode);
        }
        finally
        {
            if (decoder != NO_DECODER) Guest.Call(cpu, symbols[DESTROY], decoder);
            Guest.Call(cpu, symbols[FINALIZE]);
        }
    }

    private static Header _ReadHeader(ReadOnlySpan<byte> data)
    {
        if (data.Length is < MIN_HEADER or > MAX_INPUT || !data.StartsWith(HCA) ||
            !data[FORMAT..].StartsWith(FMT) || data[CHANNEL_COUNT] != CHANNELS)
            throw new InvalidDataException("Expected a stereo HCA title cue.");

        var header = BinaryPrimitives.ReadUInt16BigEndian(data[HEADER_LENGTH..]);
        var frames = BinaryPrimitives.ReadInt32BigEndian(data[FRAME_COUNT..]);
        var delay = BinaryPrimitives.ReadUInt16BigEndian(data[DELAY..]);
        var padding = BinaryPrimitives.ReadUInt16BigEndian(data[PADDING..]);
        if (header < MIN_HEADER || header >= data.Length || frames is <= 0 or > MAX_FRAMES ||
            frames > data.Length - header || delay + padding >= frames * FRAME_SAMPLES)
            throw new InvalidDataException("Invalid HCA title header.");

        return new Header(header, frames, delay, padding);
    }

    private static short[] _DecodeFrames(Cpu cpu, Header header, uint decoder, uint source, uint length,
        uint result, uint setFrame, uint decode)
    {
        var planes = SystemHeap.Alloc(CHANNELS * PLANE_BYTES, ALIGNMENT);
        var table = SystemHeap.Alloc(CHANNELS * WORD_BYTES);
        M.W32(table, planes);
        M.W32(table + WORD_BYTES, planes + PLANE_BYTES);
        var pcm = new short[(header.Frames * FRAME_SAMPLES - header.Delay - header.Padding) * CHANNELS];
        var offset = header.Length;
        var cursor = -header.Delay;
        Action<int> interleave = i =>
        {
            var frame = cursor + i;
            if (frame < 0 || frame >= pcm.Length / CHANNELS) return;

            var left = planes + (uint)i * FLOAT_BYTES;
            pcm[frame * CHANNELS] = _Sample(left);
            pcm[frame * CHANNELS + RIGHT_CHANNEL] = _Sample(left + PLANE_BYTES);
        };
        Action<int> decodeBlock = _ =>
        {
            _Check(Guest.Call(cpu, decode, decoder, table, SAMPLES, DEFAULT_OPTIONS, result), BLOCK_STEP);
            if (M.R32(result) != SAMPLES)
                throw new InvalidDataException("Incomplete HCA audio block.");

            IndexRange.Apply(SAMPLES, interleave);
            cursor += SAMPLES;
        };

        IndexRange.Apply(header.Frames, _ =>
        {
            if (offset >= length) throw new InvalidDataException("Truncated HCA title cue.");

            _Check(Guest.Call(cpu, setFrame, decoder, source + offset, length - offset, DEFAULT_OPTIONS, DEFAULT_OPTIONS, result), FRAME_STEP);
            var used = M.R32(result);
            if (used == 0 || used > length - offset)
                throw new InvalidDataException("Invalid HCA frame length.");

            offset += used;
            IndexRange.Apply(BLOCKS, decodeBlock);
        });
        return pcm;
    }

    private static short _Sample(uint address)
    {
        var sample = BitConverter.UInt32BitsToSingle(M.R32(address));
        if (!float.IsFinite(sample)) throw new InvalidDataException("Non-finite HCA sample.");

        return (short)Math.Clamp(MathF.Round(sample * PCM_SCALE), short.MinValue, short.MaxValue);
    }

    private static void _Check(uint status, string operation)
    {
        if (status != 0) throw new InvalidDataException($"HCA {operation} failed ({status:X8}).");
    }
}
