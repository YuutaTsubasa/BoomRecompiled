using System.Buffers.Binary;

namespace Boom.Titles.Assets;

internal sealed class AwbBank
{
    private const int MIN_OFFSET = 0;
    private const int MIN_HEADER_BYTES = 24, FORMAT_OFFSET = 8;
    private const int NEXT_BYTE = 1;
    private const int HCA_CHANNELS = 12, HCA_RATE = 13, BYTE_RADIX = 256;
    private const int HCA_SIZE = 6, DELAY = 20, BLOCK_SAMPLES = 1024;
    private const int FIRST_BLOCK = 4, LAST_BLOCK = 8, HEAD_SKIP = 12, TAIL_SKIP = 14;
    private static readonly byte[] HCA = "HCA\0"u8.ToArray();
    private static readonly byte[] FMT = "fmt\0"u8.ToArray();
    private static readonly byte[] LOOP = "loop"u8.ToArray();
    private readonly byte[] _data;
    private readonly Afs2Bank _tracks;

    public AwbBank(DiscAsset asset)
    {
        if (asset.Bytes > CueSheet.MAX_PREVIEW_BYTES) throw new InvalidDataException("Title music bank is too large.");

        using var stream = new MemoryStream(checked((int)asset.Bytes));
        asset.Copy(stream);
        _data = stream.GetBuffer();
        _tracks = Afs2Bank.Read(stream);
    }

    public PcmClip Decode(int track, Func<ReadOnlyMemory<byte>, short[]> decode)
    {
        var item = _tracks.Find(checked((uint)track));
        var data = _data.AsMemory(checked((int)item.Offset), checked((int)item.Length));
        var header = data.Span;
        if (header.Length < MIN_HEADER_BYTES || !header.StartsWith(HCA) || !header[FORMAT_OFFSET..].StartsWith(FMT))
            throw new InvalidDataException("Unsupported AWB codec");

        var channels = header[HCA_CHANNELS];
        var rate = header[HCA_RATE] * BYTE_RADIX * BYTE_RADIX + BinaryPrimitives.ReadUInt16BigEndian(header[(HCA_RATE + NEXT_BYTE)..]);
        var decoded = decode(data);
        var delay = BinaryPrimitives.ReadUInt16BigEndian(header[DELAY..]);
        var frames = decoded.Length / channels;
        var loopAt = header[..BinaryPrimitives.ReadUInt16BigEndian(header[HCA_SIZE..])].IndexOf(LOOP);
        if (loopAt < MIN_OFFSET)
            return new(rate, channels, decoded, MIN_OFFSET, null);

        var loop = header[loopAt..];
        var first = checked(BinaryPrimitives.ReadInt32BigEndian(loop[FIRST_BLOCK..]) * BLOCK_SAMPLES + BinaryPrimitives.ReadUInt16BigEndian(loop[HEAD_SKIP..]) - delay);
        var last = checked((BinaryPrimitives.ReadInt32BigEndian(loop[LAST_BLOCK..]) + NEXT_BYTE) * BLOCK_SAMPLES - BinaryPrimitives.ReadUInt16BigEndian(loop[TAIL_SKIP..]) - delay);
        if (first < MIN_OFFSET || last > frames || last <= first)
            throw new InvalidDataException("Invalid HCA loop");

        return new(rate, channels, decoded, first, last);
    }
}
