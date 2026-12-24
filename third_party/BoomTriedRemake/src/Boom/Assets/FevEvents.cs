using System.Buffers.Binary;
using System.Text;
using Boom.Remake.Collections;

namespace Boom.Remake.Assets;

internal sealed record FevCue(string Sample, float Seconds, float Gain);
internal sealed record FevSound(string Sample, float Near, float Far, ushort Mode, int LoopCount);

internal sealed class FevEvents
{
    private static readonly byte[] RIFF = "RIFF"u8.ToArray(), TYPE = "FEV "u8.ToArray(), PROJECT = "PROJ"u8.ToArray();
    public IReadOnlyList<FevCue> Timeline { get; }
    public string? Bank { get; }
    private const int WORD = sizeof(int), PAIR = WORD * 2, ONE = 1, TYPE_OFFSET = 8, CHUNKS = 12, VERSION = 0x00450000;
    private const int SIMPLE = 16, EVENT_BODY = 238, DEFINITION = 172, MIXER_ENTRY = 74, DEFINITION_HEADER = 12, SOURCE_HEADER = 12, SOURCE_TRAILER = 12;
    private readonly Dictionary<string, FevSound?> _events;
    public FevSound? Sound(string? cue) => cue == null ? null : _events.GetValueOrDefault(Path.GetFileName(cue));
    public string? Sample(string? cue) => Sound(cue)?.Sample;
    public bool Silent(string cue) => _events.TryGetValue(Path.GetFileName(cue), out var sound) && sound == null;

    public FevEvents(DiscAsset file, string category = "music", string? timeline = null)
    {
        using var stream = new MemoryStream();
        file.Copy(stream);
        var data = stream.ToArray();
        if (data.Length < CHUNKS || !data.AsSpan().StartsWith(RIFF) || !data.AsSpan(TYPE_OFFSET).StartsWith(TYPE) || U(WORD) != data.Length - PAIR)
            throw new InvalidDataException("Invalid FMOD event project");
        var top = Chunks(CHUNKS, data.Length);
        var list = top["LIST"];
        if (U(top["FMT "].Start) != VERSION || !data.AsSpan(list.Start).StartsWith(PROJECT))
            throw new InvalidDataException("Unsupported FMOD project version");
        var chunks = Chunks(list.Start + WORD, list.End);
        var strings = chunks["STRR"];
        var legacy = chunks["LGCY"];
        Bank = ReadBank();
        var count = U(strings.Start);
        var offsets = strings.Start + WORD;
        var names = checked(offsets + count * WORD);
        var keys = Enumerable.Range(default, count).Select(i => CString(checked(names + U(offsets + i * WORD)), strings.End)).ToArray();

        var categoryName = Encoding.ASCII.GetBytes(category + "\0");
        var cursor = legacy.Start;
        var ends = Sequence.Unfold<int>(() =>
        {
            var found = data.AsSpan(cursor, legacy.End - cursor).IndexOf(categoryName);
            if (found < default(int))
                return (false, default(int));
            cursor += found + categoryName.Length;
            return (true, cursor);
        }).Where(end => end >= legacy.Start + categoryName.Length + WORD && U(end - categoryName.Length - WORD) == categoryName.Length).ToArray();
        if (ends.Length == default)
            throw new InvalidDataException("Missing FMOD event category " + category);
        var records = ends.Select(end => end - EVENT_BODY - categoryName.Length).Where(at => at >= legacy.Start && U(at) == SIMPLE);
        const int ROOT_GROUP_COUNT = 20, GROUP_HEADER = 16, EVENT_COUNT = 12;
        var firstGroup = ends.First() + ROOT_GROUP_COUNT + WORD;
        var groupCount = U(firstGroup - WORD);
        var mixer = ends.Last();
        if (groupCount > ONE && groupCount <= keys.Length)
        {
            var group = firstGroup;
            var used = default(int);
            var flat = Enumerable.Range(default, groupCount).All(_ =>
            {
                if (group > legacy.End - GROUP_HEADER || U(group + WORD) != default || U(group + PAIR) != default)
                    return false;
                var size = U(group + EVENT_COUNT);
                if (size < default(int) || size > ends.Length - ONE - used)
                    return false;
                used += size;
                group = size == default ? group + GROUP_HEADER : ends[used];
                return true;
            });
            if (flat && used == ends.Length - ONE)
                mixer = group;
        }
        cursor = checked(mixer + WORD + U(mixer) * MIXER_ENTRY);
        var definitions = Enumerable.Range(default, Read()).Select(_ =>
        {
            var waves = U(cursor + PAIR);
            cursor += DEFINITION_HEADER;
            return Enumerable.Range(default, waves).Select(_ =>
            {
                const int SILENCE = 2;
                if (U(cursor) == SILENCE)
                {
                    cursor += PAIR;
                    return null;
                }
                var length = U(cursor + PAIR);
                cursor += SOURCE_HEADER;
                var end = checked(cursor + length);
                if (length <= default(int) || end > legacy.End - SOURCE_TRAILER || data[end - ONE] != default)
                    throw new InvalidDataException("Invalid FMOD wave reference");
                var source = Path.GetFileNameWithoutExtension(Encoding.UTF8.GetString(data.AsSpan(cursor, length - ONE)));
                cursor = end + SOURCE_TRAILER;
                return source;
            }).OfType<string>().ToArray();
        }).ToArray();
        const int NEAR = 56, FAR = 60, MODE = 186, LOOP_COUNT = 190;
        _events = records.ToDictionary(at => keys[U(at + WORD)], at => definitions[BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at + DEFINITION))].FirstOrDefault() is {} sample
            ? new FevSound(sample, F(at + NEAR), F(at + FAR), BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at + MODE)), U(at + LOOP_COUNT)) : null, StringComparer.OrdinalIgnoreCase);
        Timeline = timeline == null ? [] : ReadTimeline(timeline);

        FevCue[] ReadTimeline(string name)
        {
            const int LAYERED = 8, LAYERS = 168, LAYER_HEADER = 10, CLIPS = 6, CLIP_BYTES = 58, GAIN = 38, SHORT = sizeof(ushort);
            var id = Array.FindIndex(keys, key => key.Equals(Path.GetFileName(name), StringComparison.OrdinalIgnoreCase));
            var start = ends.Append(firstGroup + GROUP_HEADER).Distinct().Single(p => p <= mixer - WORD - WORD && U(p) == LAYERED && U(p + WORD) == id);
            cursor = start + LAYERS;
            var clips = Enumerable.Range(default, Read()).SelectMany(_ =>
            {
                var count = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(cursor + CLIPS));
                if (BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(cursor + CLIPS + SHORT)) != default)
                    throw new InvalidDataException("Unsupported FMOD layer effects in " + name);
                cursor += LAYER_HEADER;
                return Enumerable.Range(default, count).Select(_ =>
                {
                    var at = cursor;
                    cursor += CLIP_BYTES;
                    return new FevCue(definitions[BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at))].First(),
                        F(at + SHORT), F(at + GAIN));
                }).ToArray();
            }).ToArray();
            if (U(cursor) == default && clips.All(c => c.Seconds == default))
                return clips;
            var speed = F(cursor + PAIR);
            if (U(cursor) != ONE || speed <= default(float) || !float.IsFinite(speed))
                throw new InvalidDataException("Invalid FMOD timeline parameter in " + name);
            return clips.Select(clip => clip with { Seconds = clip.Seconds / speed }).OrderBy(clip => clip.Seconds).ToArray();
        }

        float F(int offset) => BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(offset));
        string? ReadBank()
        {
            const int SETTINGS = 20;
            var project = legacy.Start + PAIR;
            var projectLength = U(project);
            var bankCount = checked(project + WORD + projectLength);
            if (projectLength <= default(int) || bankCount > legacy.End - PAIR - SETTINGS - WORD)
                throw new InvalidDataException("Invalid FMOD project name");
            if (U(bankCount) != ONE || U(bankCount + WORD) != ONE)
                return null;
            var sizeAt = bankCount + PAIR + SETTINGS;
            var size = U(sizeAt);
            var start = sizeAt + WORD;
            if (size <= ONE || size > legacy.End - start || data[start + size - ONE] != default)
                throw new InvalidDataException("Invalid FMOD bank name");
            return Encoding.UTF8.GetString(data, start, size - ONE);
        }
        int Read()
        {
            var result = U(cursor);
            cursor += WORD;
            return result;
        }
        int U(int offset) => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset));
        string CString(int offset, int end)
        {
            if (offset < names || offset >= end)
                throw new InvalidDataException("Invalid FMOD string offset");
            var length = data.AsSpan(offset, end - offset).IndexOf((byte)default);
            return length >= default(int) ? Encoding.UTF8.GetString(data.AsSpan(offset, length)) : throw new InvalidDataException("Unterminated FMOD string");
        }
        Dictionary<string, (int Start, int End)> Chunks(int start, int end)
        {
            var position = start;
            return Sequence.Unfold<(string Tag, int Start, int End)>(() =>
            {
                if (position == end)
                    return (false, default);
                var startAt = checked(position + PAIR);
                if (startAt > end)
                    throw new InvalidDataException("Truncated RIFF chunk header");
                var size = U(position + WORD);
                var endAt = checked(startAt + size);
                if (size < default(int) || endAt > end)
                    throw new InvalidDataException("Truncated RIFF chunk payload");
                var tag = Encoding.ASCII.GetString(data, position, WORD);
                position = endAt + size % (ONE + ONE);
                return (true, (tag, startAt, endAt));
            }).ToDictionary(item => item.Tag, item => (item.Start, item.End));
        }
    }
}
