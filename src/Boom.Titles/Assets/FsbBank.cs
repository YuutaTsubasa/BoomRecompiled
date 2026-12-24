using System.Buffers.Binary;
using System.Text;
using Boom.Titles.Collections;

namespace Boom.Titles.Assets;

internal readonly record struct PcmClip(int Rate, int Channels, short[] Samples, int LoopStart, int? LoopEnd);

internal sealed class FsbBank
{
    private readonly record struct Sample(string Name, int Rate, int Channels, int Frames, int Offset, short[][] Coefficients, int LoopStart, int? LoopEnd);
    private const int START = 0;
    private const int MIN_INDEX = 0;
    private const byte TERMINATOR = 0;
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
    private const int EXTRA_TYPE_MASK = 0x7F;
    private const int EXTRA_SIZE_MASK = 0xFFFFFF;
    private const int CHANNEL_HEADER = 46;
    private const int COEFFICIENT_COUNT = 16;
    private const int COEFFICIENT_CHUNK = 7;
    private const int RATE_CHUNK = 2;
    private const int CHANNEL_CHUNK = 1;
    private const int LOOP_CHUNK = 3;
    private const int FRAME_BYTES = 8;
    private const int FRAME_SAMPLES = 14;
    private const int PAIR = 2;
    private const uint FIELD_UNIT = 1;
    private const int FLAG_BITS = 1, NEXT_SAMPLE = 1, INITIAL_SCALE = 1;
    private const int NIBBLE = 16;
    private const int SIGN = 8;
    private const int ROUNDING = 1024;
    private const int DENOMINATOR = 2048;
    private const int MAX_RATE = 192000;
    private const int MONO = 1;
    private const int STEREO = 2;
    private const int SURROUND_51 = 6;
    private const int SURROUND_71 = 8;
    private static readonly int[] CHANNELS = [MONO, STEREO, SURROUND_51, SURROUND_71];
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
        if (!_bytes.AsSpan().StartsWith(MAGIC) || _Int(VERSION) != FSB_VERSION || _Int(CODEC) != DSP_CODEC)
            throw new InvalidDataException("Expected an FSB5 DSP ADPCM bank");

        var nameTable = checked(HEADER + _Int(HEADERS_SIZE));
        _data = checked(nameTable + _Int(NAMES_SIZE));
        if (checked(_data + _Int(AUDIO_SIZE)) != memory.Length)
            throw new InvalidDataException("Incorrect FSB5 bank length");

        _samples = _Samples(nameTable);
    }

    private int _Int(int offset) => BinaryPrimitives.ReadInt32LittleEndian(_bytes.AsSpan(offset));

    private static int _Field(ulong mode, int start, int bits) =>
        checked((int)BitHelper.Extract(mode, start, BitHelper.Flag(bits) - FIELD_UNIT));

    private Dictionary<string, Sample> _Samples(int nameTable)
    {
        var cursor = HEADER;
        var samples = Enumerable.Range(START, _Int(COUNT)).Select(index =>
        {
            var mode = BinaryPrimitives.ReadUInt64LittleEndian(_bytes.AsSpan(cursor));
            cursor += MODE_BYTES;
            var more = _Field(mode, START, FLAG_BITS) != START;
            var channels = CHANNELS[_Field(mode, CHANNEL_SHIFT, CHANNEL_BITS)];
            var rate = RATES[_Field(mode, RATE_SHIFT, RATE_BITS)];
            var coefficients = Array.Empty<short[]>();
            var loopStart = MIN_INDEX;
            int? loopEnd = null;
            Sequence.Repeat(nameTable - cursor, () =>
            {
                if (!more)
                    return false;

                var chunk = BinaryPrimitives.ReadUInt32LittleEndian(_bytes.AsSpan(cursor));
                var length = (int)BitHelper.Extract(chunk, FLAG_BITS, EXTRA_SIZE_MASK);
                var kind = (int)BitHelper.Extract(chunk, EXTRA_TYPE_SHIFT, EXTRA_TYPE_MASK);
                more = BitHelper.HasAny(chunk, BitHelper.Flag(START));
                cursor += WORD;
                if (length > nameTable - cursor)
                    throw new InvalidDataException("FSB5 metadata exceeds sample header");

                switch (kind)
                {
                    case LOOP_CHUNK:
                        loopStart = _Int(cursor);
                        loopEnd = checked(_Int(cursor + WORD) + NEXT_SAMPLE);
                        break;
                    case COEFFICIENT_CHUNK:
                        coefficients = _Coefficients(length, channels, cursor);
                        break;
                    case RATE_CHUNK: rate = _Int(cursor); break;
                    case CHANNEL_CHUNK: channels = _bytes[cursor]; break;
                }

                cursor += length;
                return true;
            });
            var nameOffset = checked(nameTable + _Int(nameTable + index * WORD));
            var end = Array.IndexOf(_bytes, (byte)TERMINATOR, nameOffset, _data - nameOffset);
            if (end < nameOffset || rate <= MIN_INDEX || rate > MAX_RATE || coefficients.Length != channels)
                throw new InvalidDataException("Invalid DSP sample metadata");

            return new Sample(Encoding.UTF8.GetString(_bytes, nameOffset, end - nameOffset), rate, channels,
                _Field(mode, TOTAL_SHIFT, TOTAL_BITS), checked(_Field(mode, OFFSET_SHIFT, OFFSET_BITS) * OFFSET_UNIT), coefficients, loopStart, loopEnd);
        }).DistinctBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(s => s.Name, StringComparer.OrdinalIgnoreCase);
        if (cursor != nameTable)
            throw new InvalidDataException("Unexpected FSB5 header padding");

        return samples;
    }

    private short[][] _Coefficients(int length, int channels, int cursor)
    {
        if (length != channels * CHANNEL_HEADER)
            throw new InvalidDataException("Invalid channel coefficient table");

        return Enumerable.Range(START, channels).Select(c =>
            Enumerable.Range(START, COEFFICIENT_COUNT).Select(i => BinaryPrimitives.ReadInt16BigEndian(
                _bytes.AsSpan(cursor + c * CHANNEL_HEADER + i * SHORT))).ToArray()).ToArray();
    }

    public PcmClip Decode(string name)
    {
        var sample = _samples[name];
        var start = checked(_data + sample.Offset);
        var blocks = checked((sample.Frames + FRAME_SAMPLES - NEXT_SAMPLE) / FRAME_SAMPLES);
        if ((long)blocks * FRAME_BYTES * sample.Channels > _bytes.Length - start)
            throw new InvalidDataException("Truncated DSP ADPCM sample");

        var pcm = new short[checked(sample.Frames * sample.Channels)];
        Sequence.Range(sample.Channels, channel =>
        {
            var previous = MIN_INDEX;
            var older = MIN_INDEX;
            var coefs = sample.Coefficients[channel];
            Sequence.Range(blocks, block =>
            {
                var first = start + block * FRAME_BYTES * sample.Channels;
                byte Read(int offset) => _bytes[first + offset / PAIR * PAIR * sample.Channels + channel * PAIR + offset % PAIR];
                var header = Read(START);
                var predictor = header / NIBBLE * PAIR;
                var scale = (int)BitHelper.ShiftLeft(INITIAL_SCALE, header % NIBBLE);
                var count = Math.Min(FRAME_SAMPLES, sample.Frames - block * FRAME_SAMPLES);
                Sequence.Range(count, i =>
                {
                    var value = Read(NEXT_SAMPLE + i / PAIR);
                    var nibble = i % PAIR == START ? value / NIBBLE : value % NIBBLE;
                    if (nibble >= SIGN)
                        nibble -= NIBBLE;
                    var total = (long)nibble * scale * DENOMINATOR + ROUNDING + coefs[predictor] * previous + coefs[predictor + NEXT_SAMPLE] * older;
                    var decoded = (short)Math.Clamp(Math.Floor((double)total / DENOMINATOR), short.MinValue, short.MaxValue);
                    pcm[(block * FRAME_SAMPLES + i) * sample.Channels + channel] = decoded;
                    older = previous;
                    previous = decoded;
                });
            });
        });
        var validLoop = sample.LoopStart >= MIN_INDEX && sample.LoopEnd > sample.LoopStart && sample.LoopEnd <= sample.Frames;
        return new(sample.Rate, sample.Channels, pcm, validLoop ? sample.LoopStart : START, validLoop ? sample.LoopEnd : null);
    }

    private static int[] _Rates()
    {
        const int LOW = 4000, PHONE = 8000, FM_LOW = 11000, QUARTER_CD = 11025, WIDE = 16000;
        const int HALF_CD = 22050, HALF_STUDIO = 24000, BROADCAST = 32000, CD = 44100, STUDIO = 48000, DOUBLE_STUDIO = 96000;
        return [LOW, PHONE, FM_LOW, QUARTER_CD, WIDE, HALF_CD, HALF_STUDIO, BROADCAST, CD, STUDIO, DOUBLE_STUDIO];
    }
}
