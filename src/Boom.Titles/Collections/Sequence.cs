namespace Boom.Titles.Collections;

internal static class Sequence
{
    private readonly record struct Visitor(Action<int> Action) : IPixelVisitor
    {
        public void Visit(int index) => Action(index);
    }
    private const int START = 0;

    public static void Range(int count, Action<int> action)
    {
        var visitor = new Visitor(action);
        PixelTraversal.Apply(ref visitor, START, count);
    }

    public static IEnumerable<T> Unfold<T>(int byteCount, Func<(bool Continue, T Value)> next) =>
        Enumerable.Range(START, byteCount).Select(_ => next()).TakeWhile(step => step.Continue).Select(step => step.Value);

    public static void Repeat(int byteCount, Func<bool> next)
    {
        if (Enumerable.Range(START, byteCount).All(_ => next()) && next())
            throw new InvalidDataException("Reader exceeded its byte budget.");
    }
}
