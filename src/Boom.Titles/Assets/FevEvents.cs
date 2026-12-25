using System.Buffers.Binary;
using System.Text;
using Boom.Titles.Collections;

namespace Boom.Titles.Assets;

internal sealed class FevEvents
{
    private sealed class Project(byte[] data)
    {
        private const string CATEGORY = "music";
        private static readonly byte[] CATEGORY_NAME = Encoding.ASCII.GetBytes(CATEGORY + TERMINATOR);

        private int _Int(int offset) => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset));

        public Dictionary<string, string?> Events()
        {
            if (data.Length < CHUNKS || !data.AsSpan().StartsWith(RIFF) || !data.AsSpan(TYPE_OFFSET).StartsWith(TYPE) || _Int(WORD) != data.Length - PAIR)
                throw new InvalidDataException("Invalid FMOD event project");

            var top = _Chunks(CHUNKS, data.Length);
            var list = top[LIST];
            if (_Int(top[FORMAT].Start) != VERSION || !data.AsSpan(list.Start).StartsWith(PROJECT))
                throw new InvalidDataException("Unsupported FMOD project version");

            var chunks = _Chunks(list.Start + WORD, list.End);
            var strings = chunks[STRINGS];
            var legacy = chunks[LEGACY];
            var keys = _Keys(strings);
            var ends = _Ends(legacy);
            var records = ends.Select(end => end - EVENT_BODY - CATEGORY_NAME.Length).Where(at => at >= legacy.Start && _Int(at) == SIMPLE);
            var mixer = _Mixer(ends, keys.Length, legacy.End);
            var definitions = _Definitions(mixer, legacy.End);
            return records.ToDictionary(at => keys[_Int(at + WORD)],
                at => definitions[BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at + DEFINITION))].FirstOrDefault(), StringComparer.OrdinalIgnoreCase);
        }

        private string[] _Keys((int Start, int End) strings)
        {
            var count = _Int(strings.Start);
            var offsets = strings.Start + WORD;
            var names = checked(offsets + count * WORD);
            return Enumerable.Range(FIRST_INDEX, count).Select(i => CString(checked(names + _Int(offsets + i * WORD)), strings.End)).ToArray();

            string CString(int offset, int end)
            {
                if (offset < names || offset >= end)
                    throw new InvalidDataException("Invalid FMOD string offset");

                var length = data.AsSpan(offset, end - offset).IndexOf((byte)TRAILING_BYTE);
                return length >= START ? Encoding.UTF8.GetString(data.AsSpan(offset, length)) : throw new InvalidDataException("Unterminated FMOD string");
            }
        }

        private int[] _Ends((int Start, int End) legacy)
        {
            var cursor = legacy.Start;
            var ends = Sequence.Unfold<int>(legacy.End - legacy.Start, () =>
            {
                var found = data.AsSpan(cursor, legacy.End - cursor).IndexOf(CATEGORY_NAME);
                if (found < START)
                    return (false, START);

                cursor += found + CATEGORY_NAME.Length;
                return (true, cursor);
            }).Where(end => end >= legacy.Start + CATEGORY_NAME.Length + WORD && _Int(end - CATEGORY_NAME.Length - WORD) == CATEGORY_NAME.Length).ToArray();
            if (ends.Length == FIRST_INDEX)
                throw new InvalidDataException("Missing FMOD event category " + CATEGORY);

            return ends;
        }

        private int _Mixer(int[] ends, int keyCount, int limit)
        {
            const int ROOT_GROUP_COUNT = 20, GROUP_HEADER = 16, EVENT_COUNT = 12;
            var firstGroup = ends.First() + ROOT_GROUP_COUNT + WORD;
            var groupCount = _Int(firstGroup - WORD);
            if (groupCount <= HEADER_COUNT || groupCount > keyCount)
                return ends.Last();

            var group = firstGroup;
            var used = START;
            var flat = Enumerable.Range(FIRST_INDEX, groupCount).All(_ =>
            {
                if (group > limit - GROUP_HEADER || _Int(group + WORD) != FIRST_INDEX || _Int(group + PAIR) != FIRST_INDEX)
                    return false;

                var size = _Int(group + EVENT_COUNT);
                if (size < START || size > ends.Length - HEADER_COUNT - used)
                    return false;

                used += size;
                group = size == FIRST_INDEX ? group + GROUP_HEADER : ends[used];
                return true;
            });
            return flat && used == ends.Length - HEADER_COUNT ? group : ends.Last();
        }

        private string[][] _Definitions(int mixer, int limit)
        {
            var cursor = checked(mixer + WORD + _Int(mixer) * MIXER_ENTRY);
            return Enumerable.Range(FIRST_INDEX, Read()).Select(_ =>
            {
                var waves = _Int(cursor + PAIR);
                cursor += DEFINITION_HEADER;
                return Enumerable.Range(FIRST_INDEX, waves).Select(_ =>
                {
                    const int SILENCE = 2;
                    if (_Int(cursor) == SILENCE)
                    {
                        cursor += PAIR;
                        return null;
                    }

                    var length = _Int(cursor + PAIR);
                    cursor += SOURCE_HEADER;
                    var end = checked(cursor + length);
                    if (length <= START || end > limit - SOURCE_TRAILER || data[end - HEADER_COUNT] != FIRST_INDEX)
                        throw new InvalidDataException("Invalid FMOD wave reference");

                    var source = Path.GetFileNameWithoutExtension(Encoding.UTF8.GetString(data.AsSpan(cursor, length - HEADER_COUNT)));
                    cursor = end + SOURCE_TRAILER;
                    return source;
                }).OfType<string>().ToArray();
            }).ToArray();

            int Read()
            {
                var result = _Int(cursor);
                cursor += WORD;
                return result;
            }
        }

        private Dictionary<string, (int Start, int End)> _Chunks(int start, int end)
        {
            var position = start;
            return Sequence.Unfold<(string Tag, int Start, int End)>(end - start, () =>
            {
                if (position == end)
                    return (false, default);

                var startAt = checked(position + PAIR);
                if (startAt > end)
                    throw new InvalidDataException("Truncated RIFF chunk header");

                var size = _Int(position + WORD);
                var endAt = checked(startAt + size);
                if (size < START || endAt > end)
                    throw new InvalidDataException("Truncated RIFF chunk payload");

                var tag = Encoding.ASCII.GetString(data, position, WORD);
                position = endAt + size % (HEADER_COUNT + HEADER_COUNT);
                return (true, (tag, startAt, endAt));
            }).ToDictionary(item => item.Tag, item => (item.Start, item.End));
        }
    }

    private const string LIST = "LIST";
    private const string FORMAT = "FMT ";
    private const string STRINGS = "STRR";
    private const string LEGACY = "LGCY";
    private const int FIRST_INDEX = 0;
    private const string TERMINATOR = "\0";
    private const int START = 0;
    private const byte TRAILING_BYTE = 0;
    private static readonly byte[] RIFF = "RIFF"u8.ToArray(), TYPE = "FEV "u8.ToArray(), PROJECT = "PROJ"u8.ToArray();
    private const int WORD = sizeof(int), PAIR = WORD * 2, HEADER_COUNT = 1, TYPE_OFFSET = 8, CHUNKS = 12, VERSION = 0x00450000;
    private const int SIMPLE = 16, EVENT_BODY = 238, DEFINITION = 172, MIXER_ENTRY = 74, DEFINITION_HEADER = 12, SOURCE_HEADER = 12, SOURCE_TRAILER = 12;
    private readonly Dictionary<string, string?> _events;
    public string? Sample(string cue) => _events.GetValueOrDefault(Path.GetFileName(cue));

    public FevEvents(DiscAsset file)
    {
        using var stream = new MemoryStream();
        file.Copy(stream);
        _events = new Project(stream.ToArray()).Events();
    }
}
