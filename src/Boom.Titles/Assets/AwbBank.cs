using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Boom.Titles.Assets;

internal sealed class AwbBank
{
    private const string ADX_FORMAT = "adx";
    private const string HCA_FORMAT = "hca";
    private const int MIN_OFFSET = 0;
    private const int COUNT = 8;
    private const int NEXT_BYTE = 1, WORD = sizeof(int);
    private const int HCA_CHANNELS = 12, HCA_RATE = 13, BYTE_RADIX = 256;
    private const int HCA_SIZE = 6, DELAY = 20, PADDING = 22, BLOCK_SAMPLES = 1024;
    private const int FIRST_BLOCK = 4, LAST_BLOCK = 8, HEAD_SKIP = 12, TAIL_SKIP = 14;
    private const int ADX_MAGIC = 0x8000, ADX_CHANNELS = 7, ADX_RATE = 8, ADX_FRAMES = 12;
    private static readonly byte[] HCA = "HCA\0"u8.ToArray();
    private static readonly byte[] FMT = "fmt\0"u8.ToArray();
    private static readonly byte[] LOOP = "loop"u8.ToArray();
    private readonly byte[] _data;
    private readonly Afs2Bank _tracks;

    public AwbBank(DiscAsset asset)
    {
        using var stream = new MemoryStream(checked((int)asset.Bytes));
        asset.Copy(stream);
        _data = stream.GetBuffer();
        _tracks = Afs2Bank.Read(stream);
    }

    public PcmClip Decode(int track)
    {
        var item = _tracks.Find(checked((uint)track));
        var data = _data.AsMemory(checked((int)item.Offset), checked((int)item.Length));
        var header = data.Span;
        if (BinaryPrimitives.ReadUInt16BigEndian(header) == ADX_MAGIC)
        {
            var count = checked(BinaryPrimitives.ReadInt32BigEndian(header[ADX_FRAMES..]) * header[ADX_CHANNELS]);
            var samples = MemoryMarshal.Cast<byte, short>(MediaConvert.Pcm(data, ADX_FORMAT));
            return new(BinaryPrimitives.ReadInt32BigEndian(header[ADX_RATE..]), header[ADX_CHANNELS], samples[..count].ToArray(), MIN_OFFSET, null);
        }

        if (!header.StartsWith(HCA) || !header[COUNT..].StartsWith(FMT))
            throw new InvalidDataException("Unsupported AWB codec");

        var channels = header[HCA_CHANNELS];
        var rate = header[HCA_RATE] * BYTE_RADIX * BYTE_RADIX + BinaryPrimitives.ReadUInt16BigEndian(header[(HCA_RATE + NEXT_BYTE)..]);
        var pcm = MemoryMarshal.Cast<byte, short>(MediaConvert.Pcm(data, HCA_FORMAT));
        var delay = BinaryPrimitives.ReadUInt16BigEndian(header[DELAY..]);
        var padding = BinaryPrimitives.ReadUInt16BigEndian(header[PADDING..]);
        var frames = pcm.Length / channels - delay - padding;
        var decoded = pcm.Slice(delay * channels, checked(frames * channels)).ToArray();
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
