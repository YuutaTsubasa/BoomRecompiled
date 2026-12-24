namespace Boom;

internal static class IndexRange
{
    private readonly struct Callback(Action<int> visit) : IPixelVisitor
    {
        public void Visit(int index) => visit(index);
    }

    public static void Apply(int count, Action<int> visit)
    {
        const int start = 0;
        var visitor = new Callback(visit);
        PixelTraversal.Apply(ref visitor, start, count);
    }
}
