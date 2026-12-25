using System.Buffers.Binary;

namespace Boom.Wiiu;

/// <summary>Decodes the stereo HCA title cue once on the guest thread.</summary>
internal static class TitleAudio
{
    private const int CHANNELS = 2, BLOCKS = 8, SAMPLES = 128, FRAME_SAMPLES = BLOCKS * SAMPLES;
    private const int MAX_INPUT = 8 * 1024 * 1024, MAX_FRAMES = 8192;
    private const uint WORK_BYTES = 65536, ALIGNMENT = 128, PLANE_BYTES = SAMPLES * sizeof(float);

    public static short[] Decode(Cpu cpu, IReadOnlyDictionary<string, uint> symbols, ReadOnlySpan<byte> data)
    {
        if (data.Length is < 24 or > MAX_INPUT || !data.StartsWith("HCA\0"u8) ||
            !data[8..].StartsWith("fmt\0"u8) || data[12] != CHANNELS)
            throw new InvalidDataException("Expected a stereo HCA title cue.");

        var header = BinaryPrimitives.ReadUInt16BigEndian(data[6..]);
        var frames = BinaryPrimitives.ReadInt32BigEndian(data[16..]);
        var delay = BinaryPrimitives.ReadUInt16BigEndian(data[20..]);
        var padding = BinaryPrimitives.ReadUInt16BigEndian(data[22..]);
        if (header < 24 || header >= data.Length || frames is <= 0 or > MAX_FRAMES ||
            frames > data.Length - header || delay + padding >= frames * FRAME_SAMPLES)
            throw new InvalidDataException("Invalid HCA title header.");

        uint length = (uint)data.Length;
        var source = SystemHeap.Alloc(length + 4096, ALIGNMENT); // Zero padding for the guest bit reader.
        data.CopyTo(M.Span(source, data.Length));
        var work = SystemHeap.Alloc(WORK_BYTES, ALIGNMENT);
        var result = SystemHeap.Alloc(sizeof(uint));
        var setFrame = symbols["HCADecoder_SetFrameData"];
        var decode = symbols["HCADecoder_DecodeBlockFloat32"];

        _Check(Guest.Call(cpu, symbols["HCADecoder_Initialize"]), "initialize");
        uint decoder = 0;
        try
        {
            _Check(Guest.Call(cpu, symbols["HCADecoder_Create"], CHANNELS, 0, work, WORK_BYTES, result), "create");
            var handle = M.R32(result);
            if (handle < work || handle >= work + WORK_BYTES)
                throw new InvalidDataException("Invalid HCA decoder handle.");
            decoder = handle;

            _Check(Guest.Call(cpu, symbols["HCADecoder_DecodeHeader"], decoder, source, length, 0, 0, result), "header");
            uint offset = M.R32(result);
            if (offset != header) throw new InvalidDataException("Unexpected HCA header length.");

            // The decoder writes planar big-endian floats through a guest pointer table.
            var planes = SystemHeap.Alloc(CHANNELS * PLANE_BYTES, ALIGNMENT);
            var table = SystemHeap.Alloc(CHANNELS * sizeof(uint));
            M.W32(table, planes);
            M.W32(table + sizeof(uint), planes + PLANE_BYTES);
            var pcm = new short[(frames * FRAME_SAMPLES - delay - padding) * CHANNELS];
            int cursor = -delay;
            for (int frame = 0; frame < frames; frame++)
            {
                if (offset >= length) throw new InvalidDataException("Truncated HCA title cue.");
                _Check(Guest.Call(cpu, setFrame, decoder, source + offset, length - offset, 0, 0, result), "frame");
                var used = M.R32(result);
                if (used == 0 || used > length - offset)
                    throw new InvalidDataException("Invalid HCA frame length.");
                offset += used;

                for (int block = 0; block < BLOCKS; block++)
                {
                    _Check(Guest.Call(cpu, decode, decoder, table, SAMPLES, 0, result), "block");
                    if (M.R32(result) != SAMPLES)
                        throw new InvalidDataException("Incomplete HCA audio block.");

                    // Trim encoder delay and end padding while interleaving directly into the clip.
                    for (int i = 0; i < SAMPLES; i++, cursor++)
                    {
                        if (cursor < 0 || cursor >= pcm.Length / CHANNELS) continue;

                        uint left = planes + (uint)i * sizeof(float);
                        pcm[cursor * CHANNELS] = _Sample(left);
                        pcm[cursor * CHANNELS + 1] = _Sample(left + PLANE_BYTES);
                    }
                }
            }
            return pcm;
        }
        finally
        {
            if (decoder != 0) Guest.Call(cpu, symbols["HCADecoder_Destroy"], decoder);
            Guest.Call(cpu, symbols["HCADecoder_Finalize"]);
        }
    }

    private static short _Sample(uint address)
    {
        var sample = BitConverter.UInt32BitsToSingle(M.R32(address));
        if (!float.IsFinite(sample)) throw new InvalidDataException("Non-finite HCA sample.");
        return (short)Math.Clamp(MathF.Round(sample * 32768), short.MinValue, short.MaxValue);
    }

    private static void _Check(uint status, string operation)
    {
        if (status != 0) throw new InvalidDataException($"HCA {operation} failed ({status:X8}).");
    }
}
