using System.Buffers.Binary;

namespace Boom.Formats.Ctr;

internal static class Cia
{
    private const int HEADER_SIZE = 0x2020, ALIGNMENT = 64, BITMAP = 0x20, BYTE_BITS = 8;
    private const int CERTIFICATES = 8, TICKET = 12, METADATA = 16, FOOTER = 20, CONTENTS = 24;
    private const int TITLE_ID = 0x18C, COUNT = 0x1DE, RECORDS = 0xB04, RECORD_BYTES = 0x30;
    private const int INDEX = 4, TYPE = 6, SIZE = 8, APPLICATION = 0;
    private const uint RSA_2048_SHA_256 = 0x10004, ENCRYPTED = 1;
    private const string INVALID = "Incomplete or unsupported CIA. Choose a full US or EU base game.";
    internal const string PROTECTED = "Encrypted CIA. Choose a decrypted US or EU .cia, .cci or .3ds.";

    internal static bool Matches(ReadOnlySpan<byte> header) => BinaryPrimitives.ReadUInt32LittleEndian(header) == HEADER_SIZE;

    private static long _Aligned(long size) => (size + ALIGNMENT - 1) / ALIGNMENT * ALIGNMENT;

    internal static (ulong Program, long Offset, long Size) Read(Stream file)
    {
        const int start = 0;
        if (file.Length < HEADER_SIZE) throw new InvalidDataException(INVALID);

        file.Position = start;
        var header = new byte[HEADER_SIZE];
        file.ReadExactly(header);
        long Field(int position) => BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(position));
        var tmd = _Aligned(HEADER_SIZE) + _Aligned(Field(CERTIFICATES)) + _Aligned(Field(TICKET));
        var length = Field(METADATA);
        var offset = tmd + _Aligned(length);
        var total = BinaryPrimitives.ReadInt64LittleEndian(header.AsSpan(CONTENTS));
        if (length < RECORDS + RECORD_BYTES || total <= 0 || offset > file.Length - total ||
            Field(FOOTER) > file.Length - offset - total)
            throw new InvalidDataException(INVALID);

        file.Position = tmd;
        var metadata = new byte[RECORDS];
        file.ReadExactly(metadata);
        var count = BinaryPrimitives.ReadUInt16BigEndian(metadata.AsSpan(COUNT));
        if (BinaryPrimitives.ReadUInt32BigEndian(metadata) != RSA_2048_SHA_256 ||
            count == 0 || length != RECORDS + count * RECORD_BYTES)
            throw new InvalidDataException(INVALID);

        var program = BinaryPrimitives.ReadUInt64BigEndian(metadata.AsSpan(TITLE_ID));
        return (program, offset, _ApplicationSize(file, header, count, total));
    }

    private static long _ApplicationSize(Stream file, byte[] header, int count, long total)
    {
        const int start = 0, missing = 0;
        var record = new byte[RECORD_BYTES];
        long applicationSize = missing;
        Array.ForEach(Enumerable.Range(start, count).ToArray(), i =>
        {
            file.ReadExactly(record);
            var index = BinaryPrimitives.ReadUInt16BigEndian(record.AsSpan(INDEX));
            if (index != i) throw new InvalidDataException(INVALID);

            if (!BitHelper.IsReference(header[BITMAP + index / BYTE_BITS], index % BYTE_BITS)) return;

            var size = BinaryPrimitives.ReadInt64BigEndian(record.AsSpan(SIZE));
            if (size <= 0 || size > total) throw new InvalidDataException(INVALID);

            total -= size;
            if (index != APPLICATION) return;

            if (BitHelper.HasFlag(BinaryPrimitives.ReadUInt16BigEndian(record.AsSpan(TYPE)), ENCRYPTED))
                throw new InvalidDataException(PROTECTED);

            applicationSize = size;
        });
        if (applicationSize < Ncsd.MediaUnit || total != 0) throw new InvalidDataException(INVALID);

        return applicationSize;
    }
}
