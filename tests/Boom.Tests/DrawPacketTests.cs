using Boom.Wiiu.Gpu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class DrawPacketTests
{
    private const int FIRST = 0, NEXT = 1, PREFIX = 4;
    private const byte ORIGINAL = 42, CHANGED = 97;
    private const string CACHE = "cache", DRAW = "draw";

    internal static void Order()
    {
        var events = new List<string>();
        var batch = new GlCommandBatch<string>((command, actions) =>
        {
            actions?.ForEach(a => a());
            events.Add(command);
        });
        Action Capture(int slot) => () => events.Add(slot.ToString());

        Equal(true, batch.TryRecord(Capture));
        Equal(true, batch.TryRecord(Capture));
        Equal(true, batch.TryAppend(() => events.Add(CACHE)));
        Equal(false, batch.TryRecord(Capture));
        Equal(true, batch.NeedsFlush);
        Equal(FIRST, events.Count);
        batch.Submit(DRAW);
        Equal(false, batch.TryRecord(Capture));
        batch.Complete();
        Equal(false, batch.NeedsFlush);
        Equal(true, events.SequenceEqual([FIRST.ToString(), NEXT.ToString(), CACHE, DRAW]));
    }

    internal static void Lifetime()
    {
        var source = new GpuState
        {
            RestartIndex = ORIGINAL, AlphaRef = ORIGINAL,
            VertexShader = ORIGINAL, PixelShader = ORIGINAL, FetchShader = ORIGINAL
        };
        source.Blend[FIRST].Control = ORIGINAL;
        source.Color[FIRST] = new(default, FIRST, NEXT, false, ORIGINAL);
        var packet = new GpuState();
        packet.CopyRasterState(source);
        source.RestartIndex = CHANGED;
        source.Blend[FIRST].Control = CHANGED;
        source.Color[FIRST] = null;
        source.AlphaRef = CHANGED;
        Equal((uint)FIRST, packet.VertexShader);
        Equal((uint)FIRST, packet.PixelShader);
        Equal((uint)FIRST, packet.FetchShader);
        Equal((uint)ORIGINAL, packet.RestartIndex);
        Equal((uint)ORIGINAL, packet.Blend[FIRST].Control);
        Equal((uint)ORIGINAL, packet.Color[FIRST]!.Struct);
        Equal((float)ORIGINAL, packet.AlphaRef);

        byte[] vertices = [ORIGINAL];
        var payload = new DrawPayload();
        Equal(true, payload.Begin(PREFIX));
        Equal(true, payload.Append(vertices));
        vertices[FIRST] = CHANGED;
        Equal(ORIGINAL, payload.Bytes[PREFIX]);
        Equal(false, payload.Begin(DrawPayload.CAPACITY + NEXT));
        Equal(PREFIX + NEXT, payload.Length);
        Equal(true, payload.Begin(DrawPayload.CAPACITY));
        Equal(false, payload.Append(vertices));
        Equal(true, payload.Begin(FIRST));
        Equal(true, payload.Append(vertices));
        Equal(CHANGED, payload.Bytes[FIRST]);
    }

    private const uint ADDRESS = 0x12000000, BUFFER = 7;
    private const int STREAM_GENERATION = 8, STREAM_OFFSET = 256;

    internal static void VertexReuse()
    {
        var cache = new VertexSnapshots();
        var source = new byte[VertexSnapshots.MIN_BYTES + PREFIX];
        source[^NEXT] = ORIGINAL;
        var first = cache.Capture(ADDRESS, source)!;
        Equal(false, first.TryGetUpload(STREAM_GENERATION, out _, out _));
        first.Uploaded(STREAM_GENERATION, BUFFER, STREAM_OFFSET);
        cache.RecycleAfterDrain();
        var repeated = cache.Capture(ADDRESS, source)!;
        Equal(first, repeated);
        Equal(true, repeated.TryGetUpload(STREAM_GENERATION, out var buffer, out var offset));
        Equal(BUFFER, buffer);
        Equal((nint)STREAM_OFFSET, offset);
        Equal(false, repeated.TryGetUpload(STREAM_GENERATION + NEXT, out _, out _));
        Equal(false, first == cache.Capture(ADDRESS + PREFIX, source));
        Equal(false, first == cache.Capture(ADDRESS, source.AsSpan(PREFIX)));
        source[^NEXT] = CHANGED;
        var changed = cache.Capture(ADDRESS, source)!;
        Equal(false, first == changed);
        Equal(false, changed.TryGetUpload(STREAM_GENERATION, out _, out _));
        Equal(ORIGINAL, first.Bytes[^NEXT]);
        Equal(CHANGED, changed.Bytes[^NEXT]);
        source[FIRST] = CHANGED;
        Equal(false, changed == cache.Capture(ADDRESS, source));
        Equal((byte)FIRST, changed.Bytes[FIRST]);
    }

    internal static void VertexCapacity()
    {
        var cache = new VertexSnapshots();
        var block = new byte[VertexSnapshots.MIN_BYTES];
        Equal(true, cache.Capture(ADDRESS, block.AsSpan(NEXT)) is null);
        var held = cache.Capture(ADDRESS, block)!;
        var remaining = new byte[VertexSnapshots.CAPACITY - block.Length];
        Equal(true, cache.Capture(ADDRESS, remaining) != null);
        block[FIRST] = CHANGED;
        Equal(true, cache.Capture(ADDRESS, block) is null);
        Equal((byte)FIRST, held.Bytes[FIRST]);
        block[FIRST] = FIRST;
        Equal(held, cache.Capture(ADDRESS, block));
        cache.RecycleAfterDrain();
        var fresh = cache.Capture(ADDRESS, block);
        Equal(true, fresh != null && fresh != held);

        var payload = new DrawPayload();
        Equal(true, payload.Reserve(DrawPayload.CAPACITY - NEXT));
        Equal(false, payload.Reserve(PREFIX));
        Equal(false, payload.Reserve(-NEXT));
        Equal(true, payload.Append([ORIGINAL]));
        Equal(ORIGINAL, payload.Bytes[^NEXT]);
        Equal(false, payload.Reserve(NEXT));
    }

    internal static void CompressedTexture()
    {
        const uint bc1 = 0x31, bc3 = 0x33, flat = 0x0DE1, cube = 0x8513, layers = 1, maxElements = 2048;
        var view = new TextureView(bc1, flat, layers);
        bool Accept(TextureView requested, uint elements = maxElements, bool written = true, bool dirty = false, bool cached = false) =>
            view.CanRecordCompressed(requested, elements, written, dirty, cached);

        Equal(true, Accept(view));
        Equal(false, Accept(view, maxElements + NEXT));
        Equal(true, Accept(view, maxElements + NEXT, cached: true));
        Equal(false, Accept(view, maxElements + NEXT, dirty: true, cached: true));
        Equal(false, Accept(view, maxElements + NEXT, written: false, cached: true));
        Equal(false, Accept(view with { Format = bc3 }, maxElements + NEXT, cached: true));
        Equal(false, Accept(view, written: false));
        Equal(false, Accept(view, dirty: true));
        Equal(false, Accept(view with { Format = bc3 }));
        Equal(false, Accept(view with { Target = cube }));
        Equal(false, Accept(view with { Layers = layers + NEXT }));
    }

    internal static void InFlight()
    {
        var queue = new Queue<List<Action>?>();
        var batch = new GlCommandBatch<int>((_, commands) => queue.Enqueue(commands));
        var executed = false;
        Action Capture(int slot) => () => executed = true;

        Equal(true, batch.TryRecord(Capture));
        Equal(false, batch.TryRecord(_ => null));
        batch.Submit(FIRST);
        batch.Submit(NEXT);
        Equal(false, executed);
        Equal(true, batch.NeedsFlush);
        Equal(false, batch.TryRecord(Capture));
        queue.Dequeue()!.ForEach(command => command());
        batch.Complete();
        Equal(true, executed);
        Equal(false, batch.TryRecord(Capture));
        Equal(true, queue.Dequeue() == null);
        batch.Complete();
        Equal(true, batch.TryRecord(Capture));
    }

    private const int DRAW_WINDOW = 16;

    internal static void FullBatchReplay()
    {
        var pending = new Queue<List<Action>?>();
        var batch = new GlCommandBatch<int>((_, commands) => pending.Enqueue(commands));
        var snapshots = Enumerable.Range(FIRST, DRAW_WINDOW).Select(_ => new DrawPayload()).ToArray();
        var expected = Enumerable.Range(FIRST, DRAW_WINDOW).Select(slot => (byte)(ORIGINAL + slot)).ToList();
        var replayed = new List<byte>();
        byte[] source = [ORIGINAL];

        Action Capture(int slot)
        {
            var payload = snapshots[slot];
            Equal(true, payload.Begin(FIRST));
            Equal(true, payload.Append(source));
            return () => replayed.Add(payload.Bytes[FIRST]);
        }

        expected.ForEach(value =>
        {
            source[FIRST] = value;
            Equal(true, batch.TryRecord(Capture));
        });
        source[FIRST] = CHANGED;
        Equal(false, batch.TryRecord(Capture));
        Equal(true, batch.TryAppend(() => replayed.Add(CHANGED)));
        batch.Submit(FIRST);
        Equal(false, batch.TryRecord(Capture));
        pending.Dequeue()!.ForEach(command => command());
        batch.Complete();
        Equal(true, replayed.SequenceEqual(expected.Append(CHANGED)));
        Equal(true, batch.TryRecord(Capture));
        batch.Submit(NEXT);
        pending.Dequeue()!.ForEach(command => command());
        batch.Complete();
        Equal(true, replayed.SequenceEqual(expected.Append(CHANGED).Append(CHANGED)));
    }

    internal static void Fences()
    {
        var slots = new List<int>();
        var batch = new GlCommandBatch<int>((_, commands) => commands?.ForEach(a => a()));
        Action Capture(int slot) => () => slots.Add(slot);

        Equal(false, batch.TryRecord(_ => null));
        var expected = Enumerable.Range(FIRST, GlCommandBatch<int>.MAX_DRAWS).ToList();
        expected.ForEach(_ => Equal(true, batch.TryRecord(Capture)));
        Equal(false, batch.TryRecord(Capture));
        batch.Submit(FIRST);
        batch.Complete();
        Equal(true, slots.SequenceEqual(expected));
        Equal(true, batch.TryRecord(Capture));
        batch.Submit(NEXT);
        batch.Complete();
        Equal(FIRST, slots.Last());
    }
}
