using System.Buffers.Binary;
using System.Collections.Concurrent;

namespace Boom.Titles.Assets;

internal readonly record struct AcbWave(int Id, bool Streamed);

internal sealed class AcbCueSheet
{
    private const int START = 0, WAVE = 1, SYNTH = 2, SEQUENCE = 3, WORD = sizeof(ushort), REFERENCE = WORD + WORD;
    private const int NOTE_ON = 2000, NOTE_WITH_NUMBER = 2003, SIZE = 2, COMMAND = 3, MAX_DEPTH = 32;
    private const string NAMES = "CueNameTable", NAME = "CueName", INDEX = "CueIndex", CUES = "CueTable", DURATION = "Length";
    private const string TYPE = "ReferenceType", REF = "ReferenceIndex", WAVES = "WaveformTable", ID = "Id", STREAMED = "Streaming";
    private const string SYNTHS = "SynthTable", ITEMS = "ReferenceItems", SEQUENCES = "SequenceTable", TRACKS = "TrackTable";
    private const string TRACK_INDEX = "TrackIndex", TRACK_COUNT = "NumTracks", EVENT = "EventIndex", EVENTS = "CommandTable", COMMANDS = "Command";
    private const string BANK = "AwbFile";
    private readonly CriTable _header;
    private readonly ConcurrentDictionary<string, CriTable> _tables = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _names;
    public IEnumerable<string> Names => _names.Keys;
    public ReadOnlyMemory<byte> EmbeddedBank => _header.Blob(START, BANK);

    public AcbCueSheet(ReadOnlyMemory<byte> data)
    {
        _header = new(data);
        var names = _Table(NAMES);
        _names = Enumerable.Range(START, names.Count).Aggregate(new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase), (lookup, row) =>
        {
            var name = names.Text(row, NAME);
            if (!lookup.TryAdd(name, names.Number(row, INDEX)))
                throw new InvalidDataException($"Duplicate CRI cue name {name}.");

            return lookup;
        });
    }

    public int? Duration(string cue) => _names.TryGetValue(cue, out var row) ? _Table(CUES).Number(row, DURATION) : null;

    public IReadOnlyList<AcbWave> Waves(string cue)
    {
        if (!_names.TryGetValue(cue, out var row))
            throw new InvalidDataException($"Missing CRI cue {cue}.");

        var table = _Table(CUES);
        var result = new List<AcbWave>();
        var active = new HashSet<(int, int)>();
        var visited = new HashSet<(int, int)>();
        Visit(table.Number(row, TYPE), table.Number(row, REF));
        return Array.AsReadOnly(result.Distinct().ToArray());

        void Visit(int type, int index)
        {
            if (visited.Contains((type, index)))
                return;

            if (active.Count > MAX_DEPTH || !active.Add((type, index)))
                throw new InvalidDataException("Circular or deeply nested CRI cue.");

            switch (type)
            {
                case WAVE:
                    var wave = _Table(WAVES);
                    result.Add(new(wave.Number(index, ID), wave.Number(index, STREAMED) != START));
                    break;
                case SYNTH:
                    var refs = _Table(SYNTHS).Blob(index, ITEMS);
                    if (refs.Length % REFERENCE != START)
                        throw new InvalidDataException("Truncated CRI synth reference.");

                    Enumerable.Range(START, refs.Length / REFERENCE).ToList().ForEach(i => Visit(_Short(refs, i * REFERENCE), _Short(refs, i * REFERENCE + WORD)));
                    break;
                case SEQUENCE:
                    _VisitTracks(index, Visit);
                    break;
                default:
                    throw new InvalidDataException($"Unsupported CRI cue reference {type}.");
            }

            active.Remove((type, index));
            visited.Add((type, index));
        }
    }

    private void _VisitTracks(int index, Action<int, int> visit)
    {
        var sequence = _Table(SEQUENCES);
        var tracks = sequence.Blob(index, TRACK_INDEX);
        var count = sequence.Number(index, TRACK_COUNT);
        if (count < START || count > tracks.Length / WORD)
            throw new InvalidDataException("Truncated CRI track reference.");

        Enumerable.Range(START, count).ToList().ForEach(i =>
        {
            var evt = _Table(TRACKS).Number(_Short(tracks, i * WORD), EVENT);
            if (evt != ushort.MaxValue)
                _Commands(_Table(EVENTS).Blob(evt, COMMANDS), visit);
        });
    }

    private static void _Commands(ReadOnlyMemory<byte> bytes, Action<int, int> visit)
    {
        var offset = START;
        Enumerable.Range(START, bytes.Length).TakeWhile(_ => offset < bytes.Length).All(_ =>
        {
            if (offset > bytes.Length - COMMAND)
                throw new InvalidDataException("Truncated CRI cue command.");

            var action = _Short(bytes, offset);
            var size = bytes.Span[offset + SIZE];
            offset += COMMAND;
            if (size > bytes.Length - offset)
                throw new InvalidDataException("Oversized CRI cue command.");

            if (action is NOTE_ON or NOTE_WITH_NUMBER)
            {
                if (size < REFERENCE)
                    throw new InvalidDataException("Short CRI note reference.");

                visit(_Short(bytes, offset), _Short(bytes, offset + WORD));
            }

            offset += size;
            return true;
        });
    }

    private CriTable _Table(string name) => _tables.GetOrAdd(name, key => new(_header.Blob(START, key)));

    private static int _Short(ReadOnlyMemory<byte> bytes, int at) => BinaryPrimitives.ReadUInt16BigEndian(bytes.Span[at..]);
}
