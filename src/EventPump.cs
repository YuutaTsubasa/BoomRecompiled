namespace Boom;

internal static class EventPump
{
    public static void RunUntil(Func<bool> step)
    {
        if (step()) return;

        const long next = 1, stride = 1;
        Enumerable.InfiniteSequence(next, stride).First(_ => step());
    }
}
