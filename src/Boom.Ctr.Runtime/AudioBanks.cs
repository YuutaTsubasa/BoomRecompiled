using Boom.Formats.Ctr;
using static System.Buffers.Binary.BinaryPrimitives;
using static BitHelper;

namespace Boom.Ctr;

internal enum AudioKind { Other, Music, Voice }

internal sealed class AudioBanks
{
    private readonly record struct Signature(ulong A, ulong B, ulong C, ulong D)
    {
        internal static Signature Of(ReadOnlySpan<short> coefficients) =>
            System.Runtime.InteropServices.MemoryMarshal.Read<Signature>(
                System.Runtime.InteropServices.MemoryMarshal.AsBytes(coefficients));
    }

    private static readonly byte[] MAGIC = "FSB5"u8.ToArray();
    private const int WORD = sizeof(int), COEFFICIENT = sizeof(short), MODE = sizeof(ulong);
    private const int HEADER = 60, VERSION = 4, SAMPLES = 8, METADATA = 12, CODEC = 24;
    private const int FSB_VERSION = 1, DSP = 6, MAX_HEADER = 1024 * 1024, FIRST = 0;
    private const int CHUNK_TYPE = 25, CHUNK_MASK = 127, LENGTH_SHIFT = 1, LENGTH_MASK = 0xFFFFFF;
    private const int ADPCM = 7, RECORD = 46, COUNT = 16, MORE = 1;
    private const string MUSIC = "Music", DEMO = "MusicDemo", EXT = ".fsb";
    private const string VOICE = "_VO_", EFFORTS = "_Efforts_", BASE_EFFORTS = "_Efforts";
    private readonly Dictionary<Signature, AudioKind> _clips = new();

    internal AudioKind Identify(ReadOnlySpan<short> coefficients) =>
        coefficients.Length == COUNT ? _clips.GetValueOrDefault(Signature.Of(coefficients)) : AudioKind.Other;

    internal static AudioBanks Load(RomFs rom)
    {
        var banks = new AudioBanks();
        rom.Files.Where(file => file.Path.EndsWith(EXT, StringComparison.OrdinalIgnoreCase)).ToList().ForEach(file =>
        {
            var name = Path.GetFileNameWithoutExtension(file.Path);
            if (name.Equals(MUSIC, StringComparison.OrdinalIgnoreCase) || name.Equals(DEMO, StringComparison.OrdinalIgnoreCase))
                banks._Read(rom, file, AudioKind.Music);
            else if (name.Contains(VOICE, StringComparison.OrdinalIgnoreCase) || name.Contains(EFFORTS, StringComparison.OrdinalIgnoreCase) ||
                name.EndsWith(BASE_EFFORTS, StringComparison.OrdinalIgnoreCase))
                banks._Read(rom, file, AudioKind.Voice);
        });
        return banks;
    }

    private void _Read(RomFs rom, RomFsFile file, AudioKind kind)
    {
        if (file.Size < HEADER) return;

        try
        {
            var header = rom.Read(file with { Size = HEADER });
            var bytes = ReadUInt32LittleEndian(header.AsSpan(METADATA));
            if (bytes <= MAX_HEADER && HEADER + bytes <= file.Size)
                Index(rom.Read(file with { Size = HEADER + bytes }), kind);
        }
        catch (IOException) { }
    }

    internal void Index(byte[] header, AudioKind kind)
    {
        if (header.Length < HEADER || !header.AsSpan().StartsWith(MAGIC) ||
            ReadInt32LittleEndian(header.AsSpan(VERSION)) != FSB_VERSION ||
            ReadInt32LittleEndian(header.AsSpan(CODEC)) != DSP) return;

        var count = ReadInt32LittleEndian(header.AsSpan(SAMPLES));
        if (count <= FIRST || count > (header.Length - HEADER) / MODE) return;

        var offset = HEADER;
        var found = new List<Signature>();
        var valid = Enumerable.Range(FIRST, count).All(_ => _Sample(header, ref offset, found));
        if (!valid) return;

        found.ForEach(key =>
        {
            if (key == default) return;

            if (_clips.TryGetValue(key, out var previous) && previous != kind) _clips[key] = AudioKind.Other;
            else _clips[key] = kind;
        });
    }

    private static bool _Sample(byte[] header, ref int offset, List<Signature> found)
    {
        if (offset > header.Length - MODE) return false;

        var more = HasAny(header[offset], MORE);
        offset += MODE;
        if (!more) return true;

        var cursor = offset;
        var complete = Enumerable.Range(FIRST, (header.Length - cursor) / WORD).Any(_ =>
        {
            if (cursor > header.Length - WORD) return true;

            var chunk = ReadInt32LittleEndian(header.AsSpan(cursor));
            cursor += WORD;
            var size = Extract(chunk, LENGTH_SHIFT, LENGTH_MASK);
            if (size > header.Length - cursor) return true;

            if (Extract(chunk, CHUNK_TYPE, CHUNK_MASK) == ADPCM)
                _Coefficients(header, cursor, size, found);
            cursor += size;
            more = HasAny(chunk, MORE);
            return !more;
        });
        offset = cursor;
        return complete && !more;
    }

    private static void _Coefficients(byte[] header, int offset, int size, List<Signature> found)
    {
        if (size % RECORD != FIRST) return;

        var coefficients = new short[COUNT];
        IndexRange.Apply(size / RECORD, channel =>
        {
            IndexRange.Apply(COUNT, i => coefficients[i] = ReadInt16BigEndian(header.AsSpan(offset + channel * RECORD + i * COEFFICIENT)));
            found.Add(Signature.Of(coefficients));
        });
    }
}
