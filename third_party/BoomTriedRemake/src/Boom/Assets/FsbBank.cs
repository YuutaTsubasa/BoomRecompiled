using System.Buffers.Binary;
using System.Text;
using Boom.Remake.Collections;
using FreeRiders.Core.IO;

namespace Boom.Remake.Assets;

internal sealed record PcmClip(int Rate, int Channels, short[] Samples, int LoopStart = default, int? LoopEnd = null)
{
    private const int RIFF_OVERHEAD = 36;
    private const int PCM_HEADER = 16;
    private const ushort PCM_FORMAT = 1;
    private const int SAMPLE_BYTES = sizeof(short);
    private const ushort SAMPLE_BITS = 16;

    public void WriteWave(Stream destination)
    {
        using var writer = new BinaryWriter(destination, Encoding.UTF8, true);
        var bytes = checked(Samples.Length * SAMPLE_BYTES);
        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(checked(RIFF_OVERHEAD + bytes + (LoopEnd.HasValue ? WaveLoop.CHUNK_BYTES : default)));
        writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        writer.Write(PCM_HEADER);
        writer.Write(PCM_FORMAT);
        writer.Write(checked((ushort)Channels));
        writer.Write(Rate);
        writer.Write(checked(Rate * Channels * SAMPLE_BYTES));
        writer.Write(checked((ushort)(Channels * SAMPLE_BYTES)));
        writer.Write(SAMPLE_BITS);
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(bytes);
        writer.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(Samples.AsSpan()));
        if (LoopEnd is not {} end)
            return;
        WaveLoop.Write(writer, Rate, LoopStart, end, Samples.Length / Channels);
    }
}

internal sealed class FsbBank
{
    private sealed record Sample(string Name, int Rate, int Channels, int Frames, int Offset, short[][] Coefficients, int LoopStart, int? LoopEnd);
    private const int HEADER = 0x3c;
    private const int VERSION = 4;
    private const int COUNT = 8;
    private const int HEADERS_SIZE = 12;
    private const int NAMES_SIZE = 16;
    private const int AUDIO_SIZE = 20;
    private const int CODEC = 24;
    private const int DSP_CODEC = 6;
    private const int FSB_VERSION = 1;
    private const int MODE_BYTES = sizeof(ulong);
    private const int WORD = sizeof(uint);
    private const int SHORT = sizeof(short);
    private const int BITS = 64;
    private const int TOTAL_SHIFT = 34;
    private const int TOTAL_BITS = 30;
    private const int OFFSET_SHIFT = 7;
    private const int OFFSET_BITS = 27;
    private const int OFFSET_UNIT = 32;
    private const int CHANNEL_SHIFT = 5;
    private const int CHANNEL_BITS = 2;
    private const int RATE_SHIFT = 1;
    private const int RATE_BITS = 4;
    private const int EXTRA_TYPE_SHIFT = 25;
    private const int EXTRA_TYPE_BITS = 7;
    private const int EXTRA_SIZE_BITS = 24;
    private const int CHANNEL_HEADER = 46;
    private const int COEFFICIENT_COUNT = 16;
    private const int COEFFICIENT_CHUNK = 7;
    private const int RATE_CHUNK = 2;
    private const int CHANNEL_CHUNK = 1;
    private const int LOOP_CHUNK = 3;
    private const int FRAME_BYTES = 8;
    private const int FRAME_SAMPLES = 14;
    private const int PAIR = 2;
    private const int ONE = 1;
    private const int NIBBLE = 16;
    private const int SIGN = 8;
    private const int ROUNDING = 1024;
    private const int DENOMINATOR = 2048;
    private const int MAX_RATE = 192000;
    private const int MONO = 1;
    private const int STEREO = 2;
    private const int SIX = 6;
    private const int EIGHT = 8;
    private static readonly int[] CHANNELS = [MONO, STEREO, SIX, EIGHT];
    private static readonly int[] RATES = _Rates();
    private static readonly byte[] MAGIC = "FSB5"u8.ToArray();
    private readonly byte[] _bytes;
    private readonly Dictionary<string, Sample> _samples;
    private readonly int _data;

    public FsbBank(DiscAsset asset)
    {
        using var memory = new MemoryStream(checked((int)asset.Bytes));
        asset.Copy(memory);
        _bytes = memory.GetBuffer();
        if (!_bytes.AsSpan().StartsWith(MAGIC) || Int(VERSION) != FSB_VERSION || Int(CODEC) != DSP_CODEC)
            throw new InvalidDataException("Expected an FSB5 DSP ADPCM bank");
        var nameTable = checked(HEADER + Int(HEADERS_SIZE));
        _data = checked(nameTable + Int(NAMES_SIZE));
        if (checked(_data + Int(AUDIO_SIZE)) != memory.Length)
            throw new InvalidDataException("Incorrect FSB5 bank length");
        var cursor = HEADER;
        _samples = Enumerable.Range(default, Int(COUNT)).Select(index =>
        {
            var mode = BinaryPrimitives.ReadUInt64LittleEndian(_bytes.AsSpan(cursor));
            cursor += MODE_BYTES;
            var more = Field(mode, default, ONE) != default;
            var channels = CHANNELS[Field(mode, CHANNEL_SHIFT, CHANNEL_BITS)];
            var rate = RATES[Field(mode, RATE_SHIFT, RATE_BITS)];
            var coefficients = Array.Empty<short[]>();
            var loopStart = default(int);
            int? loopEnd = null;
            Sequence.Repeat(() =>
            {
                if (!more)
                    return false;
                var chunk = BinaryPrimitives.ReadUInt32LittleEndian(_bytes.AsSpan(cursor));
                var length = (int)BitHelper.GetBits(chunk, ONE, EXTRA_SIZE_BITS);
                var kind = (int)BitHelper.GetBits(chunk, EXTRA_TYPE_SHIFT, EXTRA_TYPE_BITS);
                more = BitHelper.GetBit(chunk, default);
                cursor += WORD;
                if (length > nameTable - cursor)
                    throw new InvalidDataException("FSB5 metadata exceeds sample header");
                switch (kind)
                {
                    case LOOP_CHUNK:
                        loopStart = Int(cursor);
                        loopEnd = checked(Int(cursor + WORD) + ONE);
                        break;
                    case COEFFICIENT_CHUNK:
                        if (length != channels * CHANNEL_HEADER)
                            throw new InvalidDataException("Invalid channel coefficient table");
                        coefficients = Enumerable.Range(default, channels).Select(c =>
                            Enumerable.Range(default, COEFFICIENT_COUNT).Select(i => BinaryPrimitives.ReadInt16BigEndian(
                                _bytes.AsSpan(cursor + c * CHANNEL_HEADER + i * SHORT))).ToArray()).ToArray();
                        break;
                    case RATE_CHUNK: rate = Int(cursor); break;
                    case CHANNEL_CHUNK: channels = _bytes[cursor]; break;
                }
                cursor += length;
                return true;
            });
            var nameOffset = checked(nameTable + Int(nameTable + index * WORD));
            var end = Array.IndexOf(_bytes, (byte)default, nameOffset, _data - nameOffset);
            if (end < nameOffset || rate <= default(int) || rate > MAX_RATE || coefficients.Length != channels)
                throw new InvalidDataException("Invalid DSP sample metadata");
            return new Sample(Encoding.UTF8.GetString(_bytes, nameOffset, end - nameOffset), rate, channels,
                Field(mode, TOTAL_SHIFT, TOTAL_BITS), checked(Field(mode, OFFSET_SHIFT, OFFSET_BITS) * OFFSET_UNIT), coefficients, loopStart, loopEnd);
        }).DistinctBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(s => s.Name, StringComparer.OrdinalIgnoreCase);
        if (cursor != nameTable)
            throw new InvalidDataException("Unexpected FSB5 header padding");

        int Int(int offset) => BinaryPrimitives.ReadInt32LittleEndian(_bytes.AsSpan(offset));
        static int Field(ulong mode, int start, int bits)
        {
            var data = (Span<byte>)stackalloc byte[MODE_BYTES];
            BinaryPrimitives.WriteUInt64BigEndian(data, mode);
            return checked((int)BitHelper.GetBitsBigEndian(data, BITS - start - bits, bits));
        }
    }

    public IEnumerable<string> Names => _samples.Keys;

    public PcmClip Decode(string name)
    {
        var sample = _samples[name];
        var start = checked(_data + sample.Offset);
        var blocks = checked((sample.Frames + FRAME_SAMPLES - ONE) / FRAME_SAMPLES);
        if ((long)blocks * FRAME_BYTES * sample.Channels > _bytes.Length - start)
            throw new InvalidDataException("Truncated DSP ADPCM sample");
        var pcm = new short[checked(sample.Frames * sample.Channels)];
        Sequence.Range(sample.Channels, channel =>
        {
            var previous = default(int);
            var older = default(int);
            var coefs = sample.Coefficients[channel];
            Sequence.Range(blocks, block =>
            {
                var first = start + block * FRAME_BYTES * sample.Channels;
                byte Read(int offset) => _bytes[first + offset / PAIR * PAIR * sample.Channels + channel * PAIR + offset % PAIR];
                var header = Read(default);
                var predictor = header / NIBBLE * PAIR;
                var scale = (int)BitHelper.ShiftLeft(ONE, header % NIBBLE);
                var count = Math.Min(FRAME_SAMPLES, sample.Frames - block * FRAME_SAMPLES);
                Sequence.Range(count, i =>
                {
                    var value = Read(ONE + i / PAIR);
                    var nibble = i % PAIR == default ? value / NIBBLE : value % NIBBLE;
                    if (nibble >= SIGN)
                        nibble -= NIBBLE;
                    var total = (long)nibble * scale * DENOMINATOR + ROUNDING + coefs[predictor] * previous + coefs[predictor + ONE] * older;
                    var decoded = (short)Math.Clamp(Math.Floor((double)total / DENOMINATOR), short.MinValue, short.MaxValue);
                    pcm[(block * FRAME_SAMPLES + i) * sample.Channels + channel] = decoded;
                    older = previous;
                    previous = decoded;
                });
            });
        });
        var validLoop = sample.LoopStart >= default(int) && sample.LoopEnd > sample.LoopStart && sample.LoopEnd <= sample.Frames;
        return new(sample.Rate, sample.Channels, pcm, validLoop ? sample.LoopStart : default, validLoop ? sample.LoopEnd : null);
    }

    private static int[] _Rates()
    {
        const int LOW = 4000, PHONE = 8000, FM_LOW = 11000, QUARTER_CD = 11025, WIDE = 16000;
        const int HALF_CD = 22050, HALF_STUDIO = 24000, BROADCAST = 32000, CD = 44100, STUDIO = 48000, DOUBLE_STUDIO = 96000;
        return [LOW, PHONE, FM_LOW, QUARTER_CD, WIDE, HALF_CD, HALF_STUDIO, BROADCAST, CD, STUDIO, DOUBLE_STUDIO];
    }
}
