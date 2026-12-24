using System.Buffers.Binary;

namespace Boom.Formats.Ctr;

public static class Blz
{
    private const int FOOTER_BYTES = 8;
    private const int EXTRA_SIZE_BYTES = 4;
    private const int FLAGS_PER_GROUP = 8;
    private const int MIN_LENGTH = 3;
    private const int MIN_DISTANCE = 3;
    private const int FIRST_BIT = 0;

    public static byte[] Decompress(ReadOnlySpan<byte> input)
    {
        var topAndBottom = BinaryPrimitives.ReadUInt32LittleEndian(input[^FOOTER_BYTES..]);
        var extra = (int)BinaryPrimitives.ReadUInt32LittleEndian(input[^EXTRA_SIZE_BYTES..]);
        var output = new byte[input.Length + extra];
        input.CopyTo(output);

        var src = input.Length - BitHelper.HighByte(topAndBottom);
        var dst = output.Length;
        var stop = input.Length - BitHelper.Low24(topAndBottom);

        void Expand(int length, int distance)
        {
            if (length <= 0) return;

            dst--;
            output[dst] = output[dst + distance];
            Expand(length - 1, distance);
        }

        void ReadGroup(byte flags, int bit)
        {
            if (src <= stop || bit == FLAGS_PER_GROUP) return;

            if (BitHelper.IsReference(flags, bit))
            {
                var high = output[--src];
                var low = output[--src];
                Expand(BitHelper.LengthField(high) + MIN_LENGTH, BitHelper.DistanceField(high, low) + MIN_DISTANCE);
            }
            else
            {
                output[--dst] = output[--src];
            }

            ReadGroup(flags, bit + 1);
        }

        void ReadUntil(int limit)
        {
            const int halves = 2;
            if (src <= limit) return;

            ReadGroup(output[--src], FIRST_BIT);
            var middle = limit + (src - limit) / halves;
            ReadUntil(middle);
            ReadUntil(limit);
        }

        ReadUntil(stop);

        if (dst != src)
            throw new InvalidDataException($"BLZ ended out of sync (src {src}, dst {dst}).");

        return output;
    }
}
