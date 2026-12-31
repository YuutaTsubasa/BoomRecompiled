using Boom.Wiiu.Gpu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class GlInvalidationTests
{
    private const string TEXTURE = "texture", BUFFER = "buffer", DRAW = "draw", COPY = "copy", FLUSH = "flush";
    private const int EMPTY = 0, WORKERS = 4, FIRST = 1, SINGLE_BATCH = 1;

    internal static void Boundaries()
    {
        var events = new List<string>();
        var queue = new Queue<(string Command, List<Action>? Pending)>();
        var batch = new GlInvalidations<string>((command, pending) => queue.Enqueue((command, pending)));
        void Dispatch()
        {
            var (command, pending) = queue.Dequeue();
            pending?.ForEach(action => action());
            events.Add(command);
            batch.Complete();
        }

        Equal(false, batch.NeedsFlush);
        Equal(true, batch.TryAppend(() => events.Add(TEXTURE)));
        Equal(true, batch.TryAppend(() => events.Add(BUFFER)));
        Equal(true, batch.NeedsFlush);
        batch.Submit(DRAW);
        batch.Submit(COPY);
        Equal(EMPTY, events.Count);
        Equal(true, batch.NeedsFlush);
        Equal(false, batch.TryAppend(() => events.Add(BUFFER)));
        Dispatch();
        Equal(false, batch.NeedsFlush);
        Equal(false, batch.TryAppend(() => events.Add(TEXTURE)));
        Dispatch();
        Equal(true, batch.TryAppend(() => events.Add(BUFFER)));
        batch.Submit(FLUSH);
        Dispatch();
        Equal(false, batch.NeedsFlush);
        Equal(true, events.SequenceEqual([TEXTURE, BUFFER, DRAW, COPY, BUFFER, FLUSH]));
    }

    internal static void Capacity()
    {
        var count = EMPTY;
        var batch = new GlInvalidations<string>((_, commands) => commands?.ForEach(command => command()));
        void Append() => count++;

        Enumerable.Range(EMPTY, GlInvalidations<string>.CAPACITY).ToList().ForEach(_ => Equal(true, batch.TryAppend(Append)));
        Equal(false, batch.TryAppend(Append));
        batch.Submit(FLUSH);
        batch.Complete();
        Equal(GlInvalidations<string>.CAPACITY, count);
        Equal(true, batch.TryAppend(Append));
    }

    internal static void ConcurrentSubmit()
    {
        var pending = new List<List<Action>?>();
        var batch = new GlInvalidations<int>((_, commands) => pending.Add(commands));
        Equal(true, batch.TryAppend(static () => { }));
        Enumerable.Range(FIRST, WORKERS).AsParallel().WithDegreeOfParallelism(WORKERS).ForAll(batch.Submit);
        Equal(WORKERS, pending.Count);
        Equal(SINGLE_BATCH, pending.First()!.Count);
        Equal(SINGLE_BATCH, pending.Count(commands => commands != null));
        pending.ForEach(_ => batch.Complete());
        Equal(true, batch.TryAppend(static () => { }));
    }
}
