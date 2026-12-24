using System.Buffers.Binary;
using System.Collections.Frozen;

namespace Boom.Titles.Assets;

internal readonly record struct Afs2Track(uint Id, long Offset, long Length);

internal sealed class Afs2Bank
{
    private const int START = 0, BYTE_WIDTH = 1, SHORT = 2, WORD = 4, LONG = 8;
    private const int HEADER = 16, OFFSET_WIDTH = 5, ID_WIDTH = 6, COUNT = 8, ALIGNMENT = 12;
    private static readonly byte[] MAGIC = "AFS2"u8.ToArray();
    private readonly FrozenDictionary<uint, Afs2Track> _byId;
    public IReadOnlyList<Afs2Track> Tracks { get; }

    private Afs2Bank(Afs2Track[] tracks)
    {
        if (tracks.DistinctBy(track => track.Id).Count() != tracks.Length)
            throw new InvalidDataException("Duplicate wave ID in AFS2 bank.");

        Tracks = Array.AsReadOnly(tracks);
        _byId = tracks.ToFrozenDictionary(track => track.Id);
    }

    public Afs2Track Find(uint id) => _byId.TryGetValue(id, out var track)
        ? track : throw new InvalidDataException($"Wave ID {id} is absent from the AFS2 bank.");

    public static Afs2Bank Read(Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead || !source.CanSeek)
            throw new ArgumentException("A seekable wave bank stream is required.", nameof(source));

        source.Position = START;
        Span<byte> header = stackalloc byte[HEADER];
        source.ReadExactly(header);
        if (!header.StartsWith(MAGIC))
            throw new InvalidDataException("Expected an AFS2 wave bank.");

        var offsetWidth = header[OFFSET_WIDTH];
        var idWidth = header[ID_WIDTH];
        var count = BinaryPrimitives.ReadUInt32LittleEndian(header[COUNT..]);
        var alignment = BinaryPrimitives.ReadUInt16LittleEndian(header[ALIGNMENT..]);
        if (alignment == START || idWidth is not (BYTE_WIDTH or SHORT or WORD) || offsetWidth is not (BYTE_WIDTH or SHORT or WORD or LONG))
            throw new InvalidDataException("Unsupported AFS2 index width or alignment.");

        var size = (long)count * (idWidth + offsetWidth) + offsetWidth;
        if (size > Array.MaxLength || size > source.Length - HEADER)
            throw new InvalidDataException("Truncated or oversized AFS2 index.");

        var table = new byte[(int)size];
        source.ReadExactly(table);
        var offsets = (int)count * idWidth;
        var first = _Number(table.AsSpan(offsets), offsetWidth);
        if (first < (ulong)(HEADER + size) || first > (ulong)source.Length)
            throw new InvalidDataException("Invalid AFS2 payload start.");

        var length = (ulong)source.Length;
        var tracks = Enumerable.Range(START, (int)count).Select(index =>
        {
            var id = (uint)_Number(table.AsSpan(index * idWidth), idWidth);
            var end = _Number(table.AsSpan(offsets + (index + BYTE_WIDTH) * offsetWidth), offsetWidth);
            var start = first + ((ulong)alignment - first % alignment) % alignment;
            if (end < start || end > length)
                throw new InvalidDataException($"Invalid AFS2 extent for wave {id}.");

            first = end;
            return new Afs2Track(id, (long)start, (long)(end - start));
        }).ToArray();
        return new(tracks);
    }

    private static ulong _Number(ReadOnlySpan<byte> value, int width) => width switch
    {
        BYTE_WIDTH => value[START],
        SHORT => BinaryPrimitives.ReadUInt16LittleEndian(value),
        WORD => BinaryPrimitives.ReadUInt32LittleEndian(value),
        LONG => BinaryPrimitives.ReadUInt64LittleEndian(value),
        _ => throw new InvalidDataException("Unsupported AFS2 index width.")
    };
}
