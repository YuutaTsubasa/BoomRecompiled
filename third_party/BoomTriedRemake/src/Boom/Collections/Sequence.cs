namespace Boom.Remake.Collections;

internal static class Sequence
{
    public static void Range(int count, Action<int> action)
    {
        var index = default(int);
        while (index < count)
            action(index++);
    }

    public static IEnumerable<T> Unfold<T>(Func<(bool Continue, T Value)> next)
    {
        while (true)
        {
            var step = next();
            if (!step.Continue)
                yield break;
            yield return step.Value;
        }
    }

    public static void Repeat(Func<bool> next)
    {
        while (next())
        {
        }
    }
}
