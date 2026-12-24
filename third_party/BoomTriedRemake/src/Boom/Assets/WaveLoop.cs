using System.Buffers.Binary;

namespace Boom.Remake.Assets;

internal static class WaveLoop
{
    private static readonly byte[] SAMPLER = "smpl"u8.ToArray();
    private const int TAG = 4, HEADER = 8, PAYLOAD = 60, PERIOD = 16, UNITY_NOTE = 20, LOOPS = 36;
    private const int EXTRA_BYTES = 40, TYPE = 48, START = 52, END = 56, FRACTION = 60, PLAYS = 64;
    private const int ONE = 1, MIDDLE_C = 60, NANOSECONDS = 1_000_000_000;
    public const int CHUNK_BYTES = HEADER + PAYLOAD;

    public static void Write(BinaryWriter writer, int rate, int start, int end, int frames)
    {
        Validate(start, end, frames);
        var chunk = new byte[CHUNK_BYTES];
        SAMPLER.AsSpan().CopyTo(chunk);
        void Set(int offset, int value) => BinaryPrimitives.WriteInt32LittleEndian(chunk.AsSpan(offset), value);
        Set(TAG, PAYLOAD);
        Set(PERIOD, NANOSECONDS / rate);
        Set(UNITY_NOTE, MIDDLE_C);
        Set(LOOPS, ONE);
        Set(START, start);
        Set(END, end - ONE);
        writer.Write(chunk);
    }

    public static (int Start, int? End) Read(ReadOnlySpan<byte> chunk, int frames)
    {
        if (chunk.IsEmpty)
            return default;
        if (chunk.Length != CHUNK_BYTES || !chunk.StartsWith(SAMPLER)
            || BinaryPrimitives.ReadInt32LittleEndian(chunk[TAG..]) != PAYLOAD
            || BinaryPrimitives.ReadInt32LittleEndian(chunk[LOOPS..]) != ONE
            || BinaryPrimitives.ReadInt32LittleEndian(chunk[EXTRA_BYTES..]) != default
            || BinaryPrimitives.ReadInt32LittleEndian(chunk[TYPE..]) != default
            || BinaryPrimitives.ReadInt32LittleEndian(chunk[FRACTION..]) != default
            || BinaryPrimitives.ReadInt32LittleEndian(chunk[PLAYS..]) != default)
            throw new InvalidDataException("Unsupported bundled WAV sampler loop.");
        var start = BinaryPrimitives.ReadInt32LittleEndian(chunk[START..]);
        var end = BinaryPrimitives.ReadUInt32LittleEndian(chunk[END..]);
        if (end >= frames)
            throw new InvalidDataException("Invalid bundled WAV loop bounds.");
        var exclusiveEnd = (int)end + ONE;
        Validate(start, exclusiveEnd, frames);
        return (start, exclusiveEnd);
    }

    public static void Validate(int start, int end, int frames)
    {
        if (start < default(int) || end <= start || end > frames)
            throw new InvalidDataException("Invalid bundled WAV loop bounds.");
    }
}
