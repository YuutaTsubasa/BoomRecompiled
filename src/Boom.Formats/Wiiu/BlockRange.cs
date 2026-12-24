namespace Boom.Formats.Wiiu;

internal static class BlockRange
{
    internal static int Split(long position, int length, int blockSize)
    {
        const int singleBlock = 0, halves = 2;
        var start = position % blockSize;
        var lastBlock = (start + length - 1) / blockSize;
        if (lastBlock == 0) return singleBlock;

        var middle = (lastBlock / halves + 1) * blockSize;
        return (int)(middle - start);
    }
}
