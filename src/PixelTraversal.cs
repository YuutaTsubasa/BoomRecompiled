namespace Boom;

internal interface IPixelVisitor
{
    void Visit(int index);
}

internal static class PixelTraversal
{
    private const int BLOCK_SIZE = 8, BRANCHES = 2, LEAF_BLOCKS = 1;

    public static void Apply<T>(ref T visitor, int start, int count) where T : struct, IPixelVisitor, allows ref struct
    {
        if (count <= 0) return;

        var blocks = count / BLOCK_SIZE;
        if (blocks > 0) _Blocks(ref visitor, start, blocks);
        _Tail(ref visitor, start + blocks * BLOCK_SIZE, count % BLOCK_SIZE);
    }

    private static void _Blocks<T>(ref T visitor, int start, int blocks) where T : struct, IPixelVisitor, allows ref struct
    {
        if (blocks != LEAF_BLOCKS)
        {
            var left = blocks / BRANCHES;
            _Blocks(ref visitor, start, left);
            _Blocks(ref visitor, start + left * BLOCK_SIZE, blocks - left);
            return;
        }

        visitor.Visit(start++);
        visitor.Visit(start++);
        visitor.Visit(start++);
        visitor.Visit(start++);
        visitor.Visit(start++);
        visitor.Visit(start++);
        visitor.Visit(start++);
        visitor.Visit(start);
    }

    private static void _Tail<T>(ref T visitor, int start, int count) where T : struct, IPixelVisitor, allows ref struct
    {
        if (count == 0) return;

        visitor.Visit(start);
        _Tail(ref visitor, start + 1, count - 1);
    }
}
